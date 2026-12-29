using System;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using PureCS.Infra.Cad;

namespace PureCS.Tasks.Common
{
    /// <summary>
    /// Shared layer creation/visibility and protected-layer counting helpers
    /// consolidated from Task05Layout and Task08CleanImpurity.
    /// </summary>
    public static class CadLayerOps
    {
        /// <summary>
        /// Ensures a layer exists (setting ACI color only on creation) and is
        /// turned on, thawed, and unlocked. Matches Task05Layout.Ops semantics.
        /// </summary>
        public static void EnsureLayer(
            Database database,
            string layerName,
            short colorIndex)
        {
            if (database == null)
            {
                throw new ArgumentNullException("database");
            }
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                LayerTable lt = (LayerTable)tr.GetObject(
                    database.LayerTableId,
                    OpenMode.ForRead);
                EnsureLayer(
                    tr,
                    lt,
                    layerName,
                    true,
                    true,
                    true,
                    true,
                    colorIndex);
                tr.Commit();
            }
        }

        /// <summary>
        /// Ensures a layer exists inside an active transaction, optionally
        /// thawing, turning on, and unlocking it without altering color.
        /// Matches Task08CleanImpurity.Ops semantics.
        /// </summary>
        public static LayerTableRecord EnsureLayer(
            Transaction tr,
            LayerTable lt,
            string layerName,
            bool thaw,
            bool turnOn,
            bool unlock)
        {
            return EnsureLayer(
                tr,
                lt,
                layerName,
                thaw,
                turnOn,
                unlock,
                false,
                7);
        }

        /// <summary>
        /// Unified EnsureLayer implementation supporting optional color
        /// initialization on creation and selective visibility/unlock flags.
        /// </summary>
        public static LayerTableRecord EnsureLayer(
            Transaction tr,
            LayerTable lt,
            string layerName,
            bool thaw,
            bool turnOn,
            bool unlock,
            bool setColorOnCreate,
            short colorIndex)
        {
            if (tr == null)
            {
                throw new ArgumentNullException("tr");
            }
            if (lt == null)
            {
                throw new ArgumentNullException("lt");
            }

            LayerTableRecord ltr;
            if (!lt.Has(layerName))
            {
                if (!lt.IsWriteEnabled)
                {
                    lt.UpgradeOpen();
                }
                ltr = new LayerTableRecord();
                ltr.Name = layerName;
                if (setColorOnCreate)
                {
                    ltr.Color = Color.FromColorIndex(
                        ColorMethod.ByAci,
                        colorIndex);
                }
                lt.Add(ltr);
                tr.AddNewlyCreatedDBObject(ltr, true);
            }
            else
            {
                ltr = (LayerTableRecord)tr.GetObject(
                    lt[layerName],
                    OpenMode.ForRead);
            }

            if ((thaw && ltr.IsFrozen) ||
                (turnOn && ltr.IsOff) ||
                (unlock && ltr.IsLocked))
            {
                if (!ltr.IsWriteEnabled)
                {
                    ltr.UpgradeOpen();
                }
                if (thaw && ltr.IsFrozen)
                {
                    ltr.IsFrozen = false;
                }
                if (turnOn && ltr.IsOff)
                {
                    ltr.IsOff = false;
                }
                if (unlock && ltr.IsLocked)
                {
                    ltr.IsLocked = false;
                }
            }

            return ltr;
        }

        /// <summary>
        /// Returns true if the entity is null or on a protected (off, frozen,
        /// locked, excluded, or isolated) layer; increments blockedCount only
        /// when LayerFilter blocks a non-null entity.
        /// </summary>
        public static bool IsEntityBlockedAndCount(
            LayerFilter filter,
            Entity ent,
            ref int blockedCount)
        {
            if (ent == null)
            {
                return true;
            }
            if (filter != null && filter.IsEntityBlocked(ent))
            {
                blockedCount++;
                return true;
            }
            return false;
        }
    }
}
