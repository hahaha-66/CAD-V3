using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task03Cut
    {
        private const string DimAssocDictionaryKey = "ACAD_DIMASSOC";
        private const string DimAssocXDataApp = "ACAD_DIMASSOC";

        private static readonly object DimProbeLock = new object();
        private static bool _dimProbeDone;
        private static MemberInfo[] _dimAssocMembers = new MemberInfo[0];
        private static bool _loggedReactorFallback;
        private static bool _loggedXDictFallback;

        private sealed class SavedDimTextState
        {
            public ObjectId Id;
            public Point3d TextPosition;
            public bool UsingDefaultTextPosition;
            public bool HasDimLinePoint;
            public Point3d DimLinePoint;
        }

        // V2 Source: src/autobh_lisp.py:576-604 (self-contained DIMDISASSOCIATE + DIMTMOVE=2 protection)
        private static void DisassociateVisibleDimensions(
            Database database,
            string cleanLayer,
            out int dimLocked,
            out int dimDisassoc)
        {
            dimLocked = 0;
            dimDisassoc = 0;
            List<ObjectId> disIds = new List<ObjectId>();
            List<SavedDimTextState> savedStates = new List<SavedDimTextState>();

            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(tr, database, cleanLayer, null);
                BlockTable bt = (BlockTable)tr.GetObject(database.BlockTableId, OpenMode.ForRead);
                BlockTableRecord ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                foreach (ObjectId oid in ms)
                {
                    if (oid.IsNull || oid.IsErased) continue;
                    Entity entity = tr.GetObject(oid, OpenMode.ForRead) as Entity;
                    if (entity == null || (!(entity is Dimension) && !(entity is Leader))) continue;
                    if (!EntityHasDimAssoc(tr, entity)) continue;
                    if (layerFilter.IsEntityBlocked(entity))
                    {
                        dimLocked++;
                        continue;
                    }
                    if (!disIds.Contains(oid))
                    {
                        disIds.Add(oid);
                        Dimension dim = entity as Dimension;
                        if (dim != null)
                        {
                            try
                            {
                                SavedDimTextState state = new SavedDimTextState();
                                state.Id = oid;
                                state.TextPosition = dim.TextPosition;
                                state.UsingDefaultTextPosition = dim.UsingDefaultTextPosition;
                                AlignedDimension aligned = dim as AlignedDimension;
                                RotatedDimension rotated = dim as RotatedDimension;
                                if (aligned != null)
                                {
                                    state.HasDimLinePoint = true;
                                    state.DimLinePoint = aligned.DimLinePoint;
                                }
                                else if (rotated != null)
                                {
                                    state.HasDimLinePoint = true;
                                    state.DimLinePoint = rotated.DimLinePoint;
                                }
                                savedStates.Add(state);
                            }
                            catch (System.Exception ex)
                            {
                                PluginLog.Warn("Task03Cut: snapshot dim text failed on " + SafeHandle(entity) + ": " + ex.Message);
                            }
                        }
                    }
                }
                tr.Commit();
            }

            if (disIds.Count == 0)
            {
                return;
            }
            dimDisassoc = disIds.Count;
            AcadNativeCmd.ClearPickFirst();
            SelectionSet ss = AcadNativeCmd.CreateSelectionSet(disIds.ToArray());
            if (ss == null)
            {
                PluginLog.Warn("Task03Cut: unable to build DIMDISASSOCIATE selection set.");
                return;
            }
            AcadNativeCmd.DimDisassociate(ss);
            int active = AcadNativeCmd.DrainCommandActive(3);
            if ((active & ~1) != 0)
            {
                PluginLog.Warn("Task03Cut: CMDACTIVE remained " + active.ToString(CultureInfo.InvariantCulture));
            }
            RestoreDimensionTextPositions(database, savedStates);
        }

        // V2 Source: src/autobh_lisp.py:576-604 (preserve DXF 11 TextPosition with DIMTMOVE=2)
        private static void RestoreDimensionTextPositions(
            Database database,
            List<SavedDimTextState> savedStates)
        {
            if (savedStates == null || savedStates.Count == 0) return;
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                for (int i = 0; i < savedStates.Count; i++)
                {
                    SavedDimTextState state = savedStates[i];
                    if (state.Id.IsNull || state.Id.IsErased) continue;
                    try
                    {
                        Dimension dim = tr.GetObject(state.Id, OpenMode.ForRead) as Dimension;
                        if (dim == null || dim.TextPosition.DistanceTo(state.TextPosition) <= 1e-6) continue;
                        dim.UpgradeOpen();
                        dim.Dimtmove = 2;
                        dim.UsingDefaultTextPosition = false;
                        dim.TextPosition = state.TextPosition;
                        if (state.HasDimLinePoint)
                        {
                            AlignedDimension aligned = dim as AlignedDimension;
                            RotatedDimension rotated = dim as RotatedDimension;
                            if (aligned != null) aligned.DimLinePoint = state.DimLinePoint;
                            else if (rotated != null) rotated.DimLinePoint = state.DimLinePoint;
                        }
                    }
                    catch (System.Exception ex)
                    {
                        PluginLog.Warn("Task03Cut: restore dim text failed: " + ex.Message);
                    }
                }
                tr.Commit();
            }
        }

        // V2 Source: src/autobh_lisp.py:543-575 (bh:dim-is-assoc)
        private static bool EntityHasDimAssoc(Transaction tr, DBObject entity)
        {
            if (HasDimAssocReactor(tr, entity)) return true;
            if (HasDimAssocExtensionDictionary(tr, entity)) return true;
            if (HasPositiveDimAssocXData(entity)) return true;
            int reflected;
            return TryReadReflectedDimAssocFlag(entity, out reflected) && reflected > 0;
        }

        // V2 Source: src/autobh_lisp.py:543-565 (ACAD_REACTORS check)
        private static bool HasDimAssocReactor(Transaction tr, DBObject entity)
        {
            ObjectIdCollection reactorIds;
            try
            {
                reactorIds = entity.GetPersistentReactorIds();
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn("Task03Cut: read ACAD_REACTORS failed: " + ex.Message);
                return false;
            }
            if (reactorIds == null) return false;
            for (int i = 0; i < reactorIds.Count; i++)
            {
                ObjectId rid = reactorIds[i];
                if (rid.IsNull || rid.IsErased) continue;
                try
                {
                    DBObject reactor = tr.GetObject(rid, OpenMode.ForRead);
                    if (IsDimAssocObject(reactor) && DimAssocFlagIsPositive(reactor, "ACAD_REACTORS"))
                    {
                        return true;
                    }
                }
                catch (System.Exception ex)
                {
                    PluginLog.Warn("Task03Cut: open reactor failed: " + ex.Message);
                }
            }
            return false;
        }

        // V2 Source: src/autobh_lisp.py:559-563 (ACAD_XDICTIONARY check)
        private static bool HasDimAssocExtensionDictionary(Transaction tr, DBObject entity)
        {
            ObjectId dictId = entity.ExtensionDictionary;
            if (dictId.IsNull || dictId.IsErased) return false;
            try
            {
                DBDictionary dict = tr.GetObject(dictId, OpenMode.ForRead) as DBDictionary;
                if (dict == null || !dict.Contains(DimAssocDictionaryKey)) return false;
                ObjectId assocId = dict.GetAt(DimAssocDictionaryKey);
                if (assocId.IsNull || assocId.IsErased) return false;
                DBObject assocObj = tr.GetObject(assocId, OpenMode.ForRead);
                return DimAssocFlagIsPositive(assocObj, "ACAD_XDICTIONARY");
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn("Task03Cut: inspect ACAD_DIMASSOC failed: " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/autobh_lisp.py:566-575 (XData group 90 check)
        private static bool HasPositiveDimAssocXData(DBObject entity)
        {
            int flag;
            return TryReadGroup90FromXData(entity, DimAssocXDataApp, out flag) && flag > 0;
        }

        // V2 Source: src/autobh_lisp.py:543-575 (RXClass check)
        private static bool IsDimAssocObject(DBObject candidate)
        {
            if (candidate == null) return false;
            try
            {
                RXClass rx = candidate.GetRXClass();
                if (rx == null) return false;
                return string.Equals(rx.DxfName, "DIMASSOC", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(rx.Name, "DIMASSOC", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(rx.Name, "AcDbDimAssoc", StringComparison.OrdinalIgnoreCase);
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn("Task03Cut: inspect reactor RXClass failed: " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/autobh_lisp.py:566-575 (DIMASSOC positive flag evaluation)
        private static bool DimAssocFlagIsPositive(DBObject assocObj, string source)
        {
            Xrecord xrec = assocObj as Xrecord;
            int val;
            if (xrec != null && TryReadGroup90(xrec.Data, out val)) return val > 0;
            if (TryReadGroup90FromXData(assocObj, DimAssocXDataApp, out val)) return val > 0;
            if (TryReadReflectedDimAssocFlag(assocObj, out val)) return val > 0;

            bool shouldLog = false;
            if (string.Equals(source, "ACAD_REACTORS", StringComparison.OrdinalIgnoreCase) && !_loggedReactorFallback)
            {
                _loggedReactorFallback = true;
                shouldLog = true;
            }
            else if (string.Equals(source, "ACAD_XDICTIONARY", StringComparison.OrdinalIgnoreCase) && !_loggedXDictFallback)
            {
                _loggedXDictFallback = true;
                shouldLog = true;
            }
            if (shouldLog)
            {
                PluginLog.Info("Task03Cut: AutoCAD 2007 " + source + " DIMASSOC reactor treated as associated.");
            }
            return true;
        }

        // V2 Source: src/autobh_lisp.py:566-575 (group 90 ResultBuffer reader)
        private static bool TryReadGroup90(ResultBuffer buffer, out int value)
        {
            value = 0;
            if (buffer == null) return false;
            try
            {
                TypedValue[] vals = buffer.AsArray();
                if (vals == null) return false;
                for (int i = 0; i < vals.Length; i++)
                {
                    if (vals[i].TypeCode == 90 && vals[i].Value != null)
                    {
                        value = Convert.ToInt32(vals[i].Value, CultureInfo.InvariantCulture);
                        return true;
                    }
                }
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn("Task03Cut: read group 90 failed: " + ex.Message);
            }
            return false;
        }

        // V2 Source: src/autobh_lisp.py:566-575 (XData group 90 reader)
        private static bool TryReadGroup90FromXData(DBObject target, string appName, out int value)
        {
            value = 0;
            ResultBuffer rb = target.GetXDataForApplication(appName);
            if (rb == null) return false;
            try
            {
                return TryReadGroup90(rb, out value);
            }
            finally
            {
                rb.Dispose();
            }
        }

        // V2 Source: src/autobh_lisp.py:566-575 (reflection probe fallback)
        private static bool TryReadReflectedDimAssocFlag(DBObject target, out int value)
        {
            value = 0;
            if (target == null) return false;
            EnsureDimReflectionProbe();
            for (int i = 0; i < _dimAssocMembers.Length; i++)
            {
                MemberInfo mi = _dimAssocMembers[i];
                try
                {
                    PropertyInfo pi = mi as PropertyInfo;
                    FieldInfo fi = mi as FieldInfo;
                    object raw = pi != null ? pi.GetValue(target, null) : (fi != null ? fi.GetValue(target) : null);
                    if (raw == null) continue;
                    value = raw is bool ? (((bool)raw) ? 1 : 0) : Convert.ToInt32(raw, CultureInfo.InvariantCulture);
                    return value != 0;
                }
                catch (System.Exception ex)
                {
                    PluginLog.Warn("Task03Cut: reflection read failed on " + mi.Name + ": " + ex.Message);
                }
            }
            return false;
        }

        // V2 Source: src/autobh_lisp.py:566-575 (reflection member cache)
        private static void EnsureDimReflectionProbe()
        {
            lock (DimProbeLock)
            {
                if (_dimProbeDone) return;
                _dimProbeDone = true;
                List<MemberInfo> members = new List<MemberInfo>();
                Type[] types = new Type[] { typeof(Dimension), typeof(Leader), typeof(DBObject) };
                string[] names = new string[] { "IsDynamicDimension", "IsAssociative", "AssocFlag", "AssociativityFlag", "AssociationFlag" };
                for (int ti = 0; ti < types.Length; ti++)
                {
                    for (int ni = 0; ni < names.Length; ni++)
                    {
                        MemberInfo[] found = types[ti].GetMember(names[ni], BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                        for (int fi = 0; fi < found.Length; fi++)
                        {
                            if (!members.Contains(found[fi])) members.Add(found[fi]);
                        }
                    }
                }
                _dimAssocMembers = members.ToArray();
            }
        }
    }
}
