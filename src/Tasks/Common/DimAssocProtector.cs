using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using PureCS.Core.Common;
using PureCS.Infra.Cad;

namespace PureCS.Tasks.Common
{
    /// <summary>
    /// Shared AutoCAD 2007 DIMDISASSOCIATE + DIMTMOVE=2 text-position
    /// protection used by Task01Bh and Task03Cut.
    /// </summary>
    public static class DimAssocProtector
    {
        private const string DimAssocDictionaryKey = "ACAD_DIMASSOC";
        private const string DimAssocXDataApp = "ACAD_DIMASSOC";

        private static readonly object ReflectionProbeLock = new object();
        private static bool _reflectionProbeDone;
        private static MemberInfo[] _assocReflectionMembers = new MemberInfo[0];
        private static readonly Dictionary<string, bool> LoggedFallbacks =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        private sealed class SavedDimTextState
        {
            public ObjectId Id;
            public Point3d TextPosition;
            public bool UsingDefaultTextPosition;
            public bool HasDimLinePoint;
            public Point3d DimLinePoint;
        }

        public static Bounds2D? TryComputeHandlesBounds(
            Database database,
            IList<string> handles)
        {
            if (database == null || handles == null || handles.Count == 0)
            {
                return null;
            }
            Bounds2D? combined = null;
            CadTaskRunner.ExecuteRead(database, delegate(Transaction tr)
            {
                for (int i = 0; i < handles.Count; i++)
                {
                    string raw = (handles[i] ?? "").Trim();
                    if (raw.Length == 0)
                    {
                        continue;
                    }
                    long handleVal;
                    ObjectId id;
                    try
                    {
                        handleVal = Convert.ToInt64(raw, 16);
                        id = database.GetObjectId(false, new Handle(handleVal), 0);
                    }
                    catch (System.Exception ex)
                    {
                        PluginLog.Warn(
                            "DimAssocProtector: invalid handle '" + raw + "': " + ex.Message);
                        continue;
                    }
                    if (id.IsNull || id.IsErased)
                    {
                        continue;
                    }
                    Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent == null)
                    {
                        continue;
                    }
                    Bounds2D? eb = TryGetEntityBounds(ent, "DimAssocProtector");
                    if (eb.HasValue)
                    {
                        combined = combined.HasValue
                            ? Bounds2D.Union(combined.Value, eb.Value)
                            : eb.Value;
                    }
                }
            });
            return combined;
        }

        private static Bounds2D? TryGetEntityBounds(Entity entity, string tag)
        {
            if (entity == null)
            {
                return null;
            }
            Bounds2D? result = null;
            try
            {
                Extents3d ext = entity.GeometricExtents;
                if (!double.IsNaN(ext.MinPoint.X) && !double.IsInfinity(ext.MinPoint.X) &&
                    !double.IsNaN(ext.MinPoint.Y) && !double.IsInfinity(ext.MinPoint.Y) &&
                    !double.IsNaN(ext.MaxPoint.X) && !double.IsInfinity(ext.MaxPoint.X) &&
                    !double.IsNaN(ext.MaxPoint.Y) && !double.IsInfinity(ext.MaxPoint.Y))
                {
                    result = new Bounds2D(
                        ext.MinPoint.X, ext.MinPoint.Y,
                        ext.MaxPoint.X, ext.MaxPoint.Y);
                }
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    tag + ": GeometricExtents unavailable on " +
                    CadEntityUtils.SafeHandle(entity) + ": " + ex.Message);
            }
            AlignedDimension aligned = entity as AlignedDimension;
            if (aligned != null)
            {
                Bounds2D pts = new Bounds2D(
                    aligned.XLine1Point.X, aligned.XLine1Point.Y,
                    aligned.XLine2Point.X, aligned.XLine2Point.Y);
                result = result.HasValue ? Bounds2D.Union(result.Value, pts) : pts;
            }
            else
            {
                RotatedDimension rotated = entity as RotatedDimension;
                if (rotated != null)
                {
                    Bounds2D pts = new Bounds2D(
                        rotated.XLine1Point.X, rotated.XLine1Point.Y,
                        rotated.XLine2Point.X, rotated.XLine2Point.Y);
                    result = result.HasValue ? Bounds2D.Union(result.Value, pts) : pts;
                }
            }
            return result;
        }

        // V2 Source: src/autobh_lisp.py:576-604 (bh:protect-assoc-dims)
        public static void DisassociateVisibleDimensions(
            Database database,
            string cleanLayer,
            string logPrefix,
            bool logRestoredCount,
            out int dimLocked,
            out int dimDisassoc)
        {
            DisassociateVisibleDimensions(
                database,
                cleanLayer,
                logPrefix,
                logRestoredCount,
                null,
                out dimLocked,
                out dimDisassoc);
        }

        // V2 Source: src/autobh_lisp.py:576-604 (bh:protect-assoc-dims, optional scope bounds)
        public static void DisassociateVisibleDimensions(
            Database database,
            string cleanLayer,
            string logPrefix,
            bool logRestoredCount,
            Bounds2D? scopeBounds,
            out int dimLocked,
            out int dimDisassoc)
        {
            string tag = string.IsNullOrEmpty(logPrefix)
                ? "DimAssocProtector"
                : logPrefix;
            dimLocked = 0;
            dimDisassoc = 0;
            if (database == null)
            {
                return;
            }

            List<ObjectId> disIds = new List<ObjectId>();
            List<SavedDimTextState> savedStates =
                new List<SavedDimTextState>();
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    transaction,
                    database,
                    cleanLayer,
                    null);
                BlockTable blockTable = (BlockTable)transaction.GetObject(
                    database.BlockTableId,
                    OpenMode.ForRead);
                BlockTableRecord modelSpace =
                    (BlockTableRecord)transaction.GetObject(
                        blockTable[BlockTableRecord.ModelSpace],
                        OpenMode.ForRead);
                foreach (ObjectId objectId in modelSpace)
                {
                    if (objectId.IsNull || objectId.IsErased)
                    {
                        continue;
                    }
                    Entity entity = transaction.GetObject(
                        objectId,
                        OpenMode.ForRead) as Entity;
                    if (entity == null ||
                        (!(entity is Dimension) && !(entity is Leader)))
                    {
                        continue;
                    }
                    if (!EntityHasDimAssoc(transaction, entity, tag))
                    {
                        continue;
                    }
                    if (scopeBounds.HasValue)
                    {
                        Bounds2D? dimBounds = TryGetEntityBounds(entity, tag);
                        if (!TaskBatchIsolation.ShouldProtectDimensionInScope(
                            scopeBounds, dimBounds, 200.0))
                        {
                            continue;
                        }
                    }
                    if (layerFilter.IsEntityBlocked(entity))
                    {
                        dimLocked++;
                        continue;
                    }
                    if (disIds.Contains(objectId))
                    {
                        continue;
                    }
                    disIds.Add(objectId);
                    Dimension dim = entity as Dimension;
                    if (dim == null)
                    {
                        continue;
                    }
                    try
                    {
                        SavedDimTextState state = new SavedDimTextState();
                        state.Id = objectId;
                        state.TextPosition = dim.TextPosition;
                        state.UsingDefaultTextPosition =
                            dim.UsingDefaultTextPosition;
                        AlignedDimension aligned = dim as AlignedDimension;
                        if (aligned != null)
                        {
                            state.HasDimLinePoint = true;
                            state.DimLinePoint = aligned.DimLinePoint;
                        }
                        else
                        {
                            RotatedDimension rotated = dim as RotatedDimension;
                            if (rotated != null)
                            {
                                state.HasDimLinePoint = true;
                                state.DimLinePoint = rotated.DimLinePoint;
                            }
                        }
                        savedStates.Add(state);
                    }
                    catch (System.Exception ex)
                    {
                        PluginLog.Warn(
                            tag + ": unable to snapshot dimension text " +
                            "position on " + CadEntityUtils.SafeHandle(entity) +
                            ": " + ex.Message);
                    }
                }
                transaction.Commit();
            }

            if (disIds.Count == 0)
            {
                return;
            }

            dimDisassoc = disIds.Count;
            AcadNativeCmd.ClearPickFirst();
            SelectionSet selectionSet =
                AcadNativeCmd.CreateSelectionSet(disIds.ToArray());
            if (selectionSet == null)
            {
                PluginLog.Warn(
                    tag + ": unable to build DIMDISASSOCIATE selection set.");
                return;
            }
            AcadNativeCmd.DimDisassociate(selectionSet);
            int active = AcadNativeCmd.DrainCommandActive(3);
            if ((active & ~1) != 0)
            {
                PluginLog.Warn(
                    tag + ": CMDACTIVE remained " +
                    active.ToString(CultureInfo.InvariantCulture) +
                    " after DIMDISASSOCIATE.");
            }
            RestoreDimensionTextPositions(
                database,
                savedStates,
                tag,
                logRestoredCount);
        }

        // Preserve original DXF 11 (TextPosition) after AutoCAD 2007's
        // _.DIMDISASSOCIATE recomputes dimension blocks and shifts text.
        private static void RestoreDimensionTextPositions(
            Database database,
            List<SavedDimTextState> savedStates,
            string tag,
            bool logRestoredCount)
        {
            if (savedStates == null || savedStates.Count == 0)
            {
                return;
            }
            int restored = 0;
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                for (int index = 0; index < savedStates.Count; index++)
                {
                    SavedDimTextState state = savedStates[index];
                    if (state.Id.IsNull || state.Id.IsErased)
                    {
                        continue;
                    }
                    try
                    {
                        Dimension dim = transaction.GetObject(
                            state.Id,
                            OpenMode.ForRead) as Dimension;
                        if (dim == null ||
                            dim.TextPosition.DistanceTo(
                                state.TextPosition) <= 1e-6)
                        {
                            continue;
                        }
                        dim.UpgradeOpen();
                        // DIMTMOVE=2 ("move text, no leader") prevents AutoCAD
                        // 2007's recomputeDimBlock from pulling DXF 10 onto DXF 11.
                        dim.Dimtmove = 2;
                        dim.UsingDefaultTextPosition = false;
                        dim.TextPosition = state.TextPosition;
                        if (state.HasDimLinePoint)
                        {
                            AlignedDimension aligned = dim as AlignedDimension;
                            if (aligned != null)
                            {
                                aligned.DimLinePoint = state.DimLinePoint;
                            }
                            else
                            {
                                RotatedDimension rotated =
                                    dim as RotatedDimension;
                                if (rotated != null)
                                {
                                    rotated.DimLinePoint = state.DimLinePoint;
                                }
                            }
                        }
                        restored++;
                    }
                    catch (System.Exception ex)
                    {
                        PluginLog.Warn(
                            tag + ": unable to restore dimension text " +
                            "position: " + ex.Message);
                    }
                }
                transaction.Commit();
            }
            if (logRestoredCount && restored > 0)
            {
                PluginLog.Info(
                    tag + ": restored original TextPosition on " +
                    restored.ToString(CultureInfo.InvariantCulture) +
                    " disassociated dimensions.");
            }
        }

        // V2 Source: src/autobh_lisp.py:543-575 (bh:dim-is-assoc)
        private static bool EntityHasDimAssoc(
            Transaction transaction,
            DBObject entity,
            string tag)
        {
            if (HasDimAssocReactor(transaction, entity, tag))
            {
                return true;
            }
            if (HasDimAssocExtensionDictionary(transaction, entity, tag))
            {
                return true;
            }
            if (HasPositiveDimAssocXData(entity, tag))
            {
                return true;
            }
            int reflected;
            return TryReadReflectedAssociationFlag(entity, tag, out reflected) &&
                reflected > 0;
        }

        // V2 Source: src/autobh_lisp.py:543-565 (bh:get-dimassoc-list)
        private static bool HasDimAssocReactor(
            Transaction transaction,
            DBObject entity,
            string tag)
        {
            ObjectIdCollection reactorIds;
            try
            {
                reactorIds = entity.GetPersistentReactorIds();
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    tag + ": unable to read ACAD_REACTORS on " +
                    CadEntityUtils.SafeHandle(entity) + ": " + ex.Message);
                return false;
            }
            if (reactorIds == null)
            {
                return false;
            }
            for (int index = 0; index < reactorIds.Count; index++)
            {
                ObjectId reactorId = reactorIds[index];
                if (reactorId.IsNull || reactorId.IsErased)
                {
                    continue;
                }
                DBObject reactor;
                try
                {
                    reactor = transaction.GetObject(
                        reactorId,
                        OpenMode.ForRead);
                }
                catch (System.Exception ex)
                {
                    PluginLog.Warn(
                        tag + ": unable to open DIMASSOC reactor on " +
                        CadEntityUtils.SafeHandle(entity) + ": " + ex.Message);
                    continue;
                }
                if (IsDimAssocObject(reactor, tag) &&
                    DimAssocFlagIsPositive(reactor, "ACAD_REACTORS", tag))
                {
                    return true;
                }
            }
            return false;
        }

        // V2 Source: src/autobh_lisp.py:559-563 (ACAD_XDICTIONARY check)
        private static bool HasDimAssocExtensionDictionary(
            Transaction transaction,
            DBObject entity,
            string tag)
        {
            ObjectId dictionaryId = entity.ExtensionDictionary;
            if (dictionaryId.IsNull || dictionaryId.IsErased)
            {
                return false;
            }
            try
            {
                DBDictionary dictionary = transaction.GetObject(
                    dictionaryId,
                    OpenMode.ForRead) as DBDictionary;
                if (dictionary == null ||
                    !dictionary.Contains(DimAssocDictionaryKey))
                {
                    return false;
                }
                ObjectId assocId = dictionary.GetAt(DimAssocDictionaryKey);
                if (assocId.IsNull || assocId.IsErased)
                {
                    return false;
                }
                DBObject assocObject = transaction.GetObject(
                    assocId,
                    OpenMode.ForRead);
                return DimAssocFlagIsPositive(
                    assocObject,
                    "ACAD_XDICTIONARY",
                    tag);
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    tag + ": unable to inspect ACAD_DIMASSOC on " +
                    CadEntityUtils.SafeHandle(entity) + ": " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/autobh_lisp.py:566-575 (XData group 90 check)
        private static bool HasPositiveDimAssocXData(
            DBObject entity,
            string tag)
        {
            int flag;
            return TryReadGroup90FromXData(
                entity,
                DimAssocXDataApp,
                tag,
                out flag) && flag > 0;
        }

        // V2 Source: src/autobh_lisp.py:543-575 (RXClass check)
        private static bool IsDimAssocObject(DBObject candidate, string tag)
        {
            if (candidate == null)
            {
                return false;
            }
            try
            {
                RXClass rxClass = candidate.GetRXClass();
                if (rxClass == null)
                {
                    return false;
                }
                return string.Equals(
                        rxClass.DxfName,
                        "DIMASSOC",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(
                        rxClass.Name,
                        "DIMASSOC",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(
                        rxClass.Name,
                        "AcDbDimAssoc",
                        StringComparison.OrdinalIgnoreCase);
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    tag + ": unable to inspect reactor DXF name: " +
                    ex.Message);
                return false;
            }
        }

        // V2 Source: src/autobh_lisp.py:566-575 (DIMASSOC positive flag check)
        private static bool DimAssocFlagIsPositive(
            DBObject assocObject,
            string source,
            string tag)
        {
            if (assocObject == null)
            {
                return false;
            }
            int flag;
            Xrecord xrecord = assocObject as Xrecord;
            if (xrecord != null && TryReadGroup90(xrecord.Data, tag, out flag))
            {
                return flag > 0;
            }
            if (TryReadGroup90FromXData(
                assocObject,
                DimAssocXDataApp,
                tag,
                out flag))
            {
                return flag > 0;
            }
            if (TryReadReflectedAssociationFlag(assocObject, tag, out flag))
            {
                return flag > 0;
            }

            if (ShouldLogFallback(tag, source))
            {
                PluginLog.Info(
                    tag + ": AutoCAD 2007 " + source +
                    " DIMASSOC flag is not exposed as managed group 90; " +
                    "the DIMASSOC reactor presence is treated as associated.");
            }
            return true;
        }

        private static bool ShouldLogFallback(string tag, string source)
        {
            string key = tag + "|" + (source ?? "");
            lock (ReflectionProbeLock)
            {
                if (LoggedFallbacks.ContainsKey(key))
                {
                    return false;
                }
                LoggedFallbacks[key] = true;
                return true;
            }
        }

        // V2 Source: src/autobh_lisp.py:566-575 (group 90 ResultBuffer reader)
        private static bool TryReadGroup90(
            ResultBuffer buffer,
            string tag,
            out int value)
        {
            value = 0;
            if (buffer == null)
            {
                return false;
            }
            try
            {
                TypedValue[] values = buffer.AsArray();
                if (values == null)
                {
                    return false;
                }
                for (int index = 0; index < values.Length; index++)
                {
                    TypedValue item = values[index];
                    if (item.TypeCode != 90 || item.Value == null)
                    {
                        continue;
                    }
                    value = Convert.ToInt32(
                        item.Value,
                        CultureInfo.InvariantCulture);
                    return true;
                }
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    tag + ": unable to read DIMASSOC group 90: " + ex.Message);
            }
            return false;
        }

        // V2 Source: src/autobh_lisp.py:566-575 (XData group 90 reader)
        private static bool TryReadGroup90FromXData(
            DBObject target,
            string applicationName,
            string tag,
            out int value)
        {
            value = 0;
            ResultBuffer buffer = target.GetXDataForApplication(
                applicationName);
            if (buffer == null)
            {
                return false;
            }
            try
            {
                return TryReadGroup90(buffer, tag, out value);
            }
            finally
            {
                buffer.Dispose();
            }
        }

        // V2 Source: src/autobh_lisp.py:566-575 (reflection probe fallback)
        private static bool TryReadReflectedAssociationFlag(
            DBObject target,
            string tag,
            out int value)
        {
            value = 0;
            if (target == null)
            {
                return false;
            }
            EnsureReflectionProbe(tag);
            for (int index = 0;
                index < _assocReflectionMembers.Length;
                index++)
            {
                MemberInfo member = _assocReflectionMembers[index];
                try
                {
                    object raw = null;
                    PropertyInfo property = member as PropertyInfo;
                    if (property != null)
                    {
                        raw = property.GetValue(target, null);
                    }
                    else
                    {
                        FieldInfo field = member as FieldInfo;
                        if (field != null)
                        {
                            raw = field.GetValue(target);
                        }
                    }
                    value = NormalizeFlagValue(raw, tag);
                    return value != 0;
                }
                catch (System.Exception ex)
                {
                    PluginLog.Warn(
                        tag + ": unable to read reflected association " +
                        "member '" + member.Name + "': " + ex.Message);
                }
            }
            return false;
        }

        // V2 Source: src/autobh_lisp.py:566-575 (reflection member cache)
        private static void EnsureReflectionProbe(string tag)
        {
            lock (ReflectionProbeLock)
            {
                if (_reflectionProbeDone)
                {
                    return;
                }
                _reflectionProbeDone = true;
                List<MemberInfo> members = new List<MemberInfo>();
                Type[] probeTypes = new Type[]
                {
                    typeof(Dimension),
                    typeof(Leader),
                    typeof(DBObject)
                };
                string[] names = new string[]
                {
                    "IsDynamicDimension",
                    "IsAssociative",
                    "AssocFlag",
                    "AssociativityFlag",
                    "AssociationFlag"
                };
                for (int typeIndex = 0;
                    typeIndex < probeTypes.Length;
                    typeIndex++)
                {
                    Type type = probeTypes[typeIndex];
                    for (int nameIndex = 0;
                        nameIndex < names.Length;
                        nameIndex++)
                    {
                        MemberInfo[] found = type.GetMember(
                            names[nameIndex],
                            BindingFlags.Public |
                            BindingFlags.Instance |
                            BindingFlags.IgnoreCase);
                        for (int foundIndex = 0;
                            foundIndex < found.Length;
                            foundIndex++)
                        {
                            if (!members.Contains(found[foundIndex]))
                            {
                                members.Add(found[foundIndex]);
                            }
                        }
                    }
                }
                _assocReflectionMembers = members.ToArray();
                if (_assocReflectionMembers.Length == 0)
                {
                    PluginLog.Info(
                        tag + ": AutoCAD 2007 does not expose " +
                        "IsDynamicDimension/AssocFlag; continuing with " +
                        "ACAD_REACTORS, ACAD_XDICTIONARY and XData checks.");
                }
            }
        }

        private static int NormalizeFlagValue(object raw, string tag)
        {
            if (raw == null)
            {
                return 0;
            }
            if (raw is bool)
            {
                return ((bool)raw) ? 1 : 0;
            }
            try
            {
                return Convert.ToInt32(raw, CultureInfo.InvariantCulture);
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    tag + ": unsupported reflected association flag value: " +
                    ex.Message);
                return 0;
            }
        }
    }
}
