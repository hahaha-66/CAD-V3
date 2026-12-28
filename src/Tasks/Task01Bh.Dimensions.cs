using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task01Bh
    {
        private const string DimAssocDictionaryKey = "ACAD_DIMASSOC";
        private const string DimAssocXDataApp = "ACAD_DIMASSOC";

        private static readonly object ReflectionProbeLock = new object();
        private static bool _reflectionProbeDone;
        private static MemberInfo[] _assocReflectionMembers = new MemberInfo[0];
        private static bool _loggedReactorFallback;
        private static bool _loggedXDictFallback;

        private sealed class SavedDimTextState
        {
            public ObjectId Id;
            public Autodesk.AutoCAD.Geometry.Point3d TextPosition;
            public bool UsingDefaultTextPosition;
            public bool HasDimLinePoint;
            public Autodesk.AutoCAD.Geometry.Point3d DimLinePoint;
        }

        // V2 Source: src/autobh_lisp.py:576-604 (bh:protect-assoc-dims)
        private static void DisassociateVisibleDimensions(
            Document document,
            Database database,
            string cleanLayer,
            out int dimLocked,
            out int dimDisassoc)
        {
            dimLocked = 0;
            dimDisassoc = 0;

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
                BlockTableRecord modelSpace = OpenModelSpace(
                    transaction,
                    database,
                    OpenMode.ForRead);
                foreach (ObjectId objectId in modelSpace)
                {
                    if (objectId.IsErased)
                    {
                        continue;
                    }
                    Entity entity = transaction.GetObject(
                        objectId,
                        OpenMode.ForRead) as Entity;
                    if (entity == null)
                    {
                        continue;
                    }
                    if (!(entity is Dimension) && !(entity is Leader))
                    {
                        continue;
                    }
                    if (!EntityHasDimAssoc(transaction, entity))
                    {
                        continue;
                    }
                    if (layerFilter.IsEntityBlocked(entity))
                    {
                        dimLocked++;
                        continue;
                    }
                    if (!disIds.Contains(objectId))
                    {
                        disIds.Add(objectId);
                        Dimension dim = entity as Dimension;
                        if (dim != null)
                        {
                            try
                            {
                                SavedDimTextState state =
                                    new SavedDimTextState();
                                state.Id = objectId;
                                state.TextPosition = dim.TextPosition;
                                state.UsingDefaultTextPosition =
                                    dim.UsingDefaultTextPosition;
                                AlignedDimension aligned =
                                    dim as AlignedDimension;
                                if (aligned != null)
                                {
                                    state.HasDimLinePoint = true;
                                    state.DimLinePoint = aligned.DimLinePoint;
                                }
                                else
                                {
                                    RotatedDimension rotated =
                                        dim as RotatedDimension;
                                    if (rotated != null)
                                    {
                                        state.HasDimLinePoint = true;
                                        state.DimLinePoint =
                                            rotated.DimLinePoint;
                                    }
                                }
                                savedStates.Add(state);
                            }
                            catch (System.Exception ex)
                            {
                                PluginLog.Warn(
                                    "Task01Bh: unable to snapshot " +
                                    "dimension text position on " +
                                    SafeEntityHandle(entity) + ": " +
                                    ex.Message);
                            }
                        }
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
            Autodesk.AutoCAD.EditorInput.SelectionSet selectionSet =
                AcadNativeCmd.CreateSelectionSet(disIds.ToArray());
            if (selectionSet == null)
            {
                PluginLog.Warn(
                    "Task01Bh: unable to build DIMDISASSOCIATE selection set.");
                return;
            }
            AcadNativeCmd.DimDisassociate(selectionSet);
            int active = AcadNativeCmd.DrainCommandActive(3);
            if ((active & ~1) != 0)
            {
                PluginLog.Warn(
                    "Task01Bh: CMDACTIVE remained " +
                    active.ToString(CultureInfo.InvariantCulture) +
                    " after DIMDISASSOCIATE.");
            }
            RestoreDimensionTextPositions(database, savedStates);
        }

        // Preserve original DXF 11 (TextPosition) after AutoCAD 2007's
        // _.DIMDISASSOCIATE recomputes dimension blocks and shifts text.
        private static void RestoreDimensionTextPositions(
            Database database,
            List<SavedDimTextState> savedStates)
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
                        if (dim == null)
                        {
                            continue;
                        }
                        if (dim.TextPosition.DistanceTo(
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
                            AlignedDimension aligned =
                                dim as AlignedDimension;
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
                            "Task01Bh: unable to restore dimension text " +
                            "position: " + ex.Message);
                    }
                }
                transaction.Commit();
            }
            if (restored > 0)
            {
                PluginLog.Info(
                    "Task01Bh: restored original TextPosition on " +
                    restored.ToString(CultureInfo.InvariantCulture) +
                    " disassociated dimensions.");
            }
        }

        // V2 Source: src/autobh_lisp.py:543-575 (bh:dim-is-assoc)
        private static bool EntityHasDimAssoc(
            Transaction transaction,
            DBObject entity)
        {
            if (HasDimAssocReactor(transaction, entity))
            {
                return true;
            }
            if (HasDimAssocExtensionDictionary(transaction, entity))
            {
                return true;
            }
            if (HasPositiveDimAssocXData(entity))
            {
                return true;
            }
            return HasReflectedAssociationFlag(entity);
        }

        // V2 Source: src/autobh_lisp.py:543-565 (bh:get-dimassoc-list)
        private static bool HasDimAssocReactor(
            Transaction transaction,
            DBObject entity)
        {
            ObjectIdCollection reactorIds;
            try
            {
                reactorIds = entity.GetPersistentReactorIds();
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task01Bh: unable to read ACAD_REACTORS on " +
                    SafeEntityHandle(entity as Entity) + ": " + ex.Message);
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
                        "Task01Bh: unable to open DIMASSOC reactor on " +
                        SafeEntityHandle(entity as Entity) + ": " +
                        ex.Message);
                    continue;
                }
                if (!IsDimAssocObject(reactor))
                {
                    continue;
                }
                if (DimAssocFlagIsPositive(
                    reactor,
                    true,
                    "ACAD_REACTORS"))
                {
                    return true;
                }
            }
            return false;
        }

        // V2 Source: src/autobh_lisp.py:559-563 (bh:get-dimassoc-list)
        private static bool HasDimAssocExtensionDictionary(
            Transaction transaction,
            DBObject entity)
        {
            ObjectId dictionaryId = entity.ExtensionDictionary;
            if (dictionaryId.IsNull || dictionaryId.IsErased)
            {
                return false;
            }
            DBDictionary dictionary;
            try
            {
                dictionary = transaction.GetObject(
                    dictionaryId,
                    OpenMode.ForRead) as DBDictionary;
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task01Bh: unable to open ACAD_XDICTIONARY on " +
                    SafeEntityHandle(entity as Entity) + ": " + ex.Message);
                return false;
            }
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
            try
            {
                DBObject assocObject = transaction.GetObject(
                    assocId,
                    OpenMode.ForRead);
                return DimAssocFlagIsPositive(
                    assocObject,
                    true,
                    "ACAD_XDICTIONARY");
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task01Bh: unable to inspect ACAD_DIMASSOC on " +
                    SafeEntityHandle(entity as Entity) + ": " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/autobh_lisp.py:566-575 (bh:dim-is-assoc)
        private static bool HasPositiveDimAssocXData(DBObject entity)
        {
            int flag;
            if (TryReadPositiveGroup90FromXData(
                entity,
                DimAssocXDataApp,
                out flag))
            {
                return flag > 0;
            }
            return false;
        }

        // V2 Source: src/autobh_lisp.py:543-575 (bh:dim-is-assoc)
        private static bool IsDimAssocObject(DBObject candidate)
        {
            if (candidate == null)
            {
                return false;
            }
            try
            {
                Autodesk.AutoCAD.Runtime.RXClass rxClass =
                    candidate.GetRXClass();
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
                    "Task01Bh: unable to inspect reactor DXF name: " +
                    ex.Message);
                return false;
            }
        }

        // V2 Source: src/autobh_lisp.py:566-575 (bh:dim-is-assoc)
        private static bool DimAssocFlagIsPositive(
            DBObject assocObject,
            bool fallbackWhenUnreadable,
            string source)
        {
            if (assocObject == null)
            {
                return false;
            }

            Xrecord xrecord = assocObject as Xrecord;
            if (xrecord != null)
            {
                int recordFlag;
                if (TryReadGroup90(xrecord.Data, out recordFlag))
                {
                    return recordFlag > 0;
                }
            }

            int xdataFlag;
            if (TryReadPositiveGroup90FromXData(
                assocObject,
                DimAssocXDataApp,
                out xdataFlag))
            {
                return xdataFlag > 0;
            }

            int reflectedFlag;
            if (TryReadReflectedAssociationFlag(
                assocObject,
                out reflectedFlag))
            {
                return reflectedFlag > 0;
            }

            if (fallbackWhenUnreadable)
            {
                bool shouldLog = false;
                if (string.Equals(
                    source,
                    "ACAD_REACTORS",
                    StringComparison.OrdinalIgnoreCase))
                {
                    if (!_loggedReactorFallback)
                    {
                        _loggedReactorFallback = true;
                        shouldLog = true;
                    }
                }
                else if (string.Equals(
                    source,
                    "ACAD_XDICTIONARY",
                    StringComparison.OrdinalIgnoreCase))
                {
                    if (!_loggedXDictFallback)
                    {
                        _loggedXDictFallback = true;
                        shouldLog = true;
                    }
                }
                else
                {
                    shouldLog = true;
                }
                if (shouldLog)
                {
                    PluginLog.Info(
                        "Task01Bh: AutoCAD 2007 " + source +
                        " DIMASSOC flag is not exposed as managed group 90; " +
                        "the DIMASSOC reactor presence is treated as associated.");
                }
                return true;
            }
            return false;
        }

        // V2 Source: src/autobh_lisp.py:566-575 (bh:dim-is-assoc)
        private static bool TryReadGroup90(
            ResultBuffer buffer,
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
                    "Task01Bh: unable to read DIMASSOC group 90: " +
                    ex.Message);
            }
            return false;
        }

        // V2 Source: src/autobh_lisp.py:566-575 (bh:dim-is-assoc)
        private static bool TryReadPositiveGroup90FromXData(
            DBObject target,
            string applicationName,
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
                return TryReadGroup90(buffer, out value);
            }
            finally
            {
                buffer.Dispose();
            }
        }

        // V2 Source: src/autobh_lisp.py:566-575 (bh:dim-is-assoc)
        private static bool HasReflectedAssociationFlag(DBObject target)
        {
            int value;
            return TryReadReflectedAssociationFlag(target, out value) &&
                value > 0;
        }

        // V2 Source: src/autobh_lisp.py:566-575 (bh:dim-is-assoc)
        private static bool TryReadReflectedAssociationFlag(
            DBObject target,
            out int value)
        {
            value = 0;
            if (target == null)
            {
                return false;
            }
            EnsureReflectionProbe();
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
                    value = NormalizeFlagValue(raw);
                    return value != 0;
                }
                catch (System.Exception ex)
                {
                    PluginLog.Warn(
                        "Task01Bh: unable to read reflected association " +
                        "member '" + member.Name + "': " + ex.Message);
                }
            }
            return false;
        }

        // V2 Source: src/autobh_lisp.py:566-575 (bh:dim-is-assoc)
        private static void EnsureReflectionProbe()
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
                        "Task01Bh: AutoCAD 2007 does not expose " +
                        "IsDynamicDimension/AssocFlag; continuing with " +
                        "ACAD_REACTORS, ACAD_XDICTIONARY and XData checks.");
                }
            }
        }

        // V2 Source: src/autobh_lisp.py:566-575 (bh:dim-is-assoc)
        private static int NormalizeFlagValue(object raw)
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
                return Convert.ToInt32(
                    raw,
                    CultureInfo.InvariantCulture);
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task01Bh: unsupported reflected association " +
                    "flag value: " + ex.Message);
                return 0;
            }
        }
    }
}
