using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using PureCS.Contracts;
using PureCS.Core.Impurity;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task08CleanImpurity
    {
        private sealed class ApplyCleanupOutcome
        {
            public bool Success;
            public string ErrorMessage;
            public int OkCount;
            public int BadCount;
            public int RevertedCount;
            public int MovedCount;
            public string ClayerSwitchedFrom;
            public string ClayerSwitchedTo;
            public List<string> FailedHandles;

            // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:456-464 (#REVERT/#MOVED/#DONE)
            public ApplyCleanupOutcome()
            {
                ErrorMessage = "";
                ClayerSwitchedFrom = "";
                ClayerSwitchedTo = "";
                FailedHandles = new List<string>();
            }
        }

        private sealed class PromptDeleteOutcome
        {
            public bool Deleted;
            public int OkCount;
            public int BadCount;
        }

        private sealed class ApplyRestoreOutcome
        {
            public bool Success;
            public string ErrorMessage;
            public int CandidateCount;
            public int SkippedCount;
            public int UnlockedLayersCount;
            public List<string> RestoredHandles;
            public List<string> FallbackHandles;
            public List<string> FailedHandles;
            public List<string> RestoredLayers;

            // V2 Source: src/impurity_cleanup_cad.py:459-485 (restore outcome)
            public ApplyRestoreOutcome()
            {
                ErrorMessage = "";
                RestoredHandles = new List<string>();
                FallbackHandles = new List<string>();
                FailedHandles = new List<string>();
                RestoredLayers = new List<string>();
            }
        }

        private sealed class GrayBlockContext
        {
            public Transaction Tr;
            public Database Db;
            public BlockTable Bt;
            public string Stamp;
            public int ColorAci;
            public int Seq;
            public Dictionary<string, string> Map;

            // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:84-169 (ic:get-gray-block)
            public GrayBlockContext(Transaction tr, Database db, BlockTable bt, string stamp, int colorAci)
            {
                Tr = tr;
                Db = db;
                Bt = bt;
                Stamp = stamp;
                ColorAci = colorAci;
                Map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:24-480 (build_apply_lisp)
        private static ApplyCleanupOutcome ApplyCleanupTransaction(
            Database database,
            string cleanLayer,
            string cleanMode,
            int cleanColor,
            string safeLayer,
            string cleanOutputLayer,
            string stampStr,
            List<string> isolateHandles,
            List<string> checkKeepHandles,
            List<string> moveHandles)
        {
            ApplyCleanupOutcome outcome = new ApplyCleanupOutcome();
            bool isDelete = string.Equals(cleanMode, ImpurityConsts.CLEAN_MODE_DELETE, StringComparison.OrdinalIgnoreCase);
            Color grayColor = Color.FromColorIndex(ColorMethod.ByAci, (short)cleanColor);

            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                Dictionary<string, LayerTableRecord> unlockedSrc =
                    new Dictionary<string, LayerTableRecord>(StringComparer.OrdinalIgnoreCase);
                LayerTableRecord cleanLtr = null;
                try
                {
                    LayerTable lt = (LayerTable)tr.GetObject(database.LayerTableId, OpenMode.ForRead);
                    BlockTable bt = (BlockTable)tr.GetObject(database.BlockTableId, OpenMode.ForRead);

                    if (!isDelete)
                    {
                        cleanLtr = EnsureLayer(tr, lt, cleanLayer, true, true, true);
                        cleanLtr.Color = grayColor;
                        string fromLa;
                        string toLa;
                        if (SwitchAwayFromLayerIfCurrent(tr, database, lt, cleanLayer, safeLayer, out fromLa, out toLa))
                        {
                            outcome.ClayerSwitchedFrom = fromLa;
                            outcome.ClayerSwitchedTo = toLa;
                        }
                    }

                    GrayBlockContext grayCtx = new GrayBlockContext(tr, database, bt, stampStr, cleanColor);
                    List<ObjectId> isoIds = new List<ObjectId>();

                    for (int i = 0; i < isolateHandles.Count; i++)
                    {
                        string handle = isolateHandles[i];
                        ObjectId id = ResolveHandle(database, handle);
                        if (id.IsNull || id.IsErased)
                        {
                            outcome.BadCount++;
                            outcome.FailedHandles.Add("MISS|" + handle);
                            continue;
                        }
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null)
                        {
                            outcome.BadCount++;
                            outcome.FailedHandles.Add("MISS|" + handle);
                            continue;
                        }

                        EnsureSourceLayerUnlocked(tr, lt, ent.Layer, cleanLayer, unlockedSrc);
                        try
                        {
                            ent.UpgradeOpen();
                            if (isDelete)
                            {
                                ent.Erase(true);
                                if (ent.IsErased || id.IsErased)
                                {
                                    outcome.OkCount++;
                                }
                                else
                                {
                                    outcome.BadCount++;
                                    outcome.FailedHandles.Add("DEL_FAIL|" + handle);
                                }
                            }
                            else
                            {
                                XDataIc.Attach(tr, database, ent, stampStr);
                                if (ent is BlockReference)
                                {
                                    BlockReference br = (BlockReference)ent;
                                    string origName = GetBlockName(tr, br);
                                    string grayName = GetOrCreateGrayBlock(grayCtx, origName, 0);
                                    if (!string.IsNullOrEmpty(grayName) && bt.Has(grayName))
                                    {
                                        br.BlockTableRecord = bt[grayName];
                                    }
                                    IsolateSubAttribs(tr, database, lt, br, cleanLayer, grayColor, stampStr, unlockedSrc);
                                }

                                ent.Layer = cleanLayer;
                                ent.Color = grayColor;
                                ApplyDimensionColorIfNeeded(ent, grayColor);

                                if (Defaults.IsSameLayer(ent.Layer, cleanLayer))
                                {
                                    outcome.OkCount++;
                                    isoIds.Add(id);
                                }
                                else
                                {
                                    outcome.BadCount++;
                                    outcome.FailedHandles.Add("MOVE_FAIL|" + handle);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            PluginLog.Warn("Task08CleanImpurity: failed processing handle " + handle + ": " + ex.Message);
                            outcome.BadCount++;
                            outcome.FailedHandles.Add("ERR|" + handle);
                        }
                    }

                    RelockSourceLayers(unlockedSrc);

                    if (!string.IsNullOrEmpty(cleanOutputLayer))
                    {
                        EnsureLayer(tr, lt, cleanOutputLayer, true, true, true);
                    }

                    if (checkKeepHandles != null && checkKeepHandles.Count > 0)
                    {
                        Dictionary<string, bool> moveSet = new Dictionary<string, bool>(StringComparer.Ordinal);
                        if (moveHandles != null)
                        {
                            for (int i = 0; i < moveHandles.Count; i++)
                            {
                                moveSet[moveHandles[i]] = true;
                            }
                        }
                        HashSetLike restoredLayerSet = new HashSetLike();
                        for (int i = 0; i < checkKeepHandles.Count; i++)
                        {
                            string kh = checkKeepHandles[i];
                            ObjectId id = ResolveHandle(database, kh);
                            if (id.IsNull || id.IsErased) continue;
                            Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (ent == null) continue;

                            if (!isDelete && Defaults.IsSameLayer(ent.Layer, cleanLayer))
                            {
                                if (RestoreOneEntity(tr, database, lt, bt, ent, false, unlockedSrc, restoredLayerSet))
                                {
                                    outcome.RevertedCount++;
                                }
                            }
                            if (!string.IsNullOrEmpty(cleanOutputLayer) &&
                                (moveHandles == null || moveSet.ContainsKey(kh)))
                            {
                                if (MoveEntityToCleanOutput(tr, lt, ent, cleanOutputLayer, cleanLayer, unlockedSrc))
                                {
                                    outcome.MovedCount++;
                                }
                            }
                        }
                    }

                    RelockSourceLayers(unlockedSrc);

                    if (!isDelete && cleanLtr != null)
                    {
                        if (isoIds.Count > 0)
                        {
                            SendEntitiesToBottom(tr, bt, isoIds, cleanLayer);
                        }
                        string f2;
                        string t2;
                        SwitchAwayFromLayerIfCurrent(tr, database, lt, cleanLayer, safeLayer, out f2, out t2);
                        cleanLtr.UpgradeOpen();
                        if (cleanLtr.IsFrozen) cleanLtr.IsFrozen = false;
                        cleanLtr.IsOff = false;
                        cleanLtr.IsLocked = true;
                    }

                    tr.Commit();
                    outcome.Success = true;
                    return outcome;
                }
                catch (Exception ex)
                {
                    PluginLog.Exception("Task08CleanImpurity: apply transaction aborted", ex);
                    tr.Abort();
                    outcome.Success = false;
                    outcome.ErrorMessage = ex.Message;
                    return outcome;
                }
                finally
                {
                    RelockSourceLayers(unlockedSrc);
                }
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:84-169 (ic:get-gray-block)
        private static string GetOrCreateGrayBlock(GrayBlockContext ctx, string origName, int depth)
        {
            if (string.IsNullOrEmpty(origName) || depth > 16) return "";
            string cached;
            if (ctx.Map.TryGetValue(origName, out cached)) return cached;
            if (!ctx.Bt.Has(origName)) return "";

            BlockTableRecord bdef = (BlockTableRecord)ctx.Tr.GetObject(ctx.Bt[origName], OpenMode.ForRead);
            if (bdef.IsFromExternalReference || bdef.IsLayout) return "";

            string newName;
            do
            {
                ctx.Seq++;
                newName = "IC_G_" + ctx.Stamp + "_" + ctx.Seq.ToString(CultureInfo.InvariantCulture);
            } while (ctx.Bt.Has(newName));

            ctx.Map[origName] = newName;
            try
            {
                ctx.Bt.UpgradeOpen();
                BlockTableRecord newBlk = new BlockTableRecord();
                newBlk.Name = newName;
                newBlk.Origin = bdef.Origin;
                ObjectId newBlkId = ctx.Bt.Add(newBlk);
                ctx.Tr.AddNewlyCreatedDBObject(newBlk, true);

                ObjectIdCollection srcIds = new ObjectIdCollection();
                foreach (ObjectId sid in bdef)
                {
                    if (!sid.IsNull && !sid.IsErased) srcIds.Add(sid);
                }
                if (srcIds.Count > 0)
                {
                    IdMapping idMap = new IdMapping();
                    ctx.Db.DeepCloneObjects(srcIds, newBlkId, idMap, false);
                }

                Color grayColor = Color.FromColorIndex(ColorMethod.ByAci, (short)ctx.ColorAci);
                foreach (ObjectId cid in newBlk)
                {
                    if (cid.IsNull || cid.IsErased) continue;
                    Entity cent = ctx.Tr.GetObject(cid, OpenMode.ForWrite) as Entity;
                    if (cent == null) continue;
                    if (cent is BlockReference)
                    {
                        BlockReference subBr = (BlockReference)cent;
                        string subOrig = GetBlockName(ctx.Tr, subBr);
                        string subGray = GetOrCreateGrayBlock(ctx, subOrig, depth + 1);
                        if (!string.IsNullOrEmpty(subGray) && ctx.Bt.Has(subGray))
                        {
                            subBr.BlockTableRecord = ctx.Bt[subGray];
                        }
                    }
                    cent.Layer = "0";
                    cent.Color = grayColor;
                    ApplyDimensionColorIfNeeded(cent, grayColor);
                }
                return newName;
            }
            catch (Exception ex)
            {
                ctx.Map.Remove(origName);
                PluginLog.Warn("Task08CleanImpurity: gray block clone failed for '" + origName + "': " + ex.Message);
                return "";
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:258-274 (ic:isolate-sub-attribs)
        private static void IsolateSubAttribs(
            Transaction tr,
            Database database,
            LayerTable lt,
            BlockReference br,
            string cleanLayer,
            Color grayColor,
            string stampStr,
            Dictionary<string, LayerTableRecord> unlockedSrc)
        {
            if (br.AttributeCollection == null || br.AttributeCollection.Count == 0) return;
            foreach (ObjectId attId in br.AttributeCollection)
            {
                if (attId.IsNull || attId.IsErased) continue;
                try
                {
                    AttributeReference ar = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                    if (ar == null) continue;
                    EnsureSourceLayerUnlocked(tr, lt, ar.Layer, cleanLayer, unlockedSrc);
                    ar.UpgradeOpen();
                    XDataIc.Attach(tr, database, ar, stampStr);
                    ar.Layer = cleanLayer;
                    ar.Color = grayColor;
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("Task08CleanImpurity: attribute isolate failed: " + ex.Message);
                }
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:170-200 (ic:send-to-bottom)
        private static void SendEntitiesToBottom(
            Transaction tr,
            BlockTable bt,
            List<ObjectId> entityIds,
            string cleanLayer)
        {
            ObjectIdCollection valid = new ObjectIdCollection();
            for (int i = 0; i < entityIds.Count; i++)
            {
                ObjectId id = entityIds[i];
                if (id.IsNull || id.IsErased) continue;
                Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent != null && Defaults.IsSameLayer(ent.Layer, cleanLayer))
                {
                    valid.Add(id);
                }
            }
            if (valid.Count == 0) return;
            try
            {
                BlockTableRecord ms = (BlockTableRecord)tr.GetObject(
                    bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                ObjectId dotId = ms.DrawOrderTableId;
                if (!dotId.IsNull && !dotId.IsErased)
                {
                    DrawOrderTable dot = tr.GetObject(dotId, OpenMode.ForWrite) as DrawOrderTable;
                    if (dot != null)
                    {
                        dot.MoveToBottom(valid);
                    }
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: MoveToBottom failed: " + ex.Message);
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:345-383 (ic:move-to-clean-output)
        private static bool MoveEntityToCleanOutput(
            Transaction tr,
            LayerTable lt,
            Entity entity,
            string outputLayer,
            string cleanLayer,
            Dictionary<string, LayerTableRecord> unlockedSrc)
        {
            string srcLayer = entity.Layer ?? "0";
            if (Defaults.IsSameLayer(srcLayer, outputLayer)) return true;

            try
            {
                EnsureSourceLayerUnlocked(tr, lt, srcLayer, cleanLayer, unlockedSrc);
                int rawColor = entity.ColorIndex;
                Color preserved = entity.Color;
                if (rawColor == 256 && lt.Has(srcLayer))
                {
                    LayerTableRecord sltr = (LayerTableRecord)tr.GetObject(lt[srcLayer], OpenMode.ForRead);
                    preserved = sltr.Color;
                }
                entity.UpgradeOpen();
                entity.Layer = outputLayer;
                if (preserved != null && preserved.ColorMethod != ColorMethod.ByLayer)
                {
                    entity.Color = preserved;
                }
                return Defaults.IsSameLayer(entity.Layer, outputLayer);
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: move to output layer failed: " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:819-923 (build_prompt_delete_lisp)
        private static PromptDeleteOutcome PromptAndDeleteIsolated(
            Document document,
            Database database,
            string cleanLayer,
            string safeLayer,
            List<string> isolateHandles,
            int isolatedCount)
        {
            PromptDeleteOutcome outcome = new PromptDeleteOutcome();
            Editor editor = document.Editor;
            if (editor == null) return outcome;

            PromptKeywordOptions pko = new PromptKeywordOptions(
                "\n[一键净图] 已将 " + isolatedCount.ToString(CultureInfo.InvariantCulture) +
                " 个杂质变灰置底锁定在“" + cleanLayer + "”。是否删除本次隔离的灰色杂质？");
            pko.Keywords.Add("Yes");
            pko.Keywords.Add("No");
            pko.Keywords.Default = "No";
            pko.AllowNone = true;

            PluginLog.StopRunTimer();
            PromptResult pr = editor.GetKeywords(pko);
            if (pr.Status != PromptStatus.OK ||
                !string.Equals(pr.StringResult, "Yes", StringComparison.OrdinalIgnoreCase))
            {
                return outcome;
            }

            if (PluginLog.HasRunTimer)
            {
                PluginLog.StartRunTimer();
            }
            outcome.Deleted = true;
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                LayerTableRecord cleanLtr = null;
                try
                {
                    LayerTable lt = (LayerTable)tr.GetObject(database.LayerTableId, OpenMode.ForRead);
                    if (lt.Has(cleanLayer))
                    {
                        cleanLtr = (LayerTableRecord)tr.GetObject(lt[cleanLayer], OpenMode.ForWrite);
                        cleanLtr.IsLocked = false;
                    }
                    for (int i = 0; i < isolateHandles.Count; i++)
                    {
                        ObjectId id = ResolveHandle(database, isolateHandles[i]);
                        if (id.IsNull || id.IsErased)
                        {
                            outcome.BadCount++;
                            continue;
                        }
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null)
                        {
                            outcome.BadCount++;
                            continue;
                        }
                        if (!Defaults.IsSameLayer(ent.Layer, cleanLayer) && !XDataIc.IsIsolated(ent))
                        {
                            outcome.BadCount++;
                            continue;
                        }
                        ent.UpgradeOpen();
                        ent.Erase(true);
                        if (ent.IsErased || id.IsErased) outcome.OkCount++;
                        else outcome.BadCount++;
                    }
                    if (cleanLtr != null)
                    {
                        string f;
                        string t;
                        SwitchAwayFromLayerIfCurrent(tr, database, lt, cleanLayer, safeLayer, out f, out t);
                        cleanLtr.IsLocked = true;
                    }
                    tr.Commit();
                }
                catch (Exception ex)
                {
                    PluginLog.Exception("Task08CleanImpurity: prompt-delete transaction aborted", ex);
                    tr.Abort();
                    outcome.BadCount = isolateHandles.Count;
                }
            }
            PluginLog.StopRunTimer();
            return outcome;
        }

        // V2 Source: src/impurity_cleanup_cad.py:424-496 (restore candidates query)
        internal static List<string> CollectRestoreCandidateHandles(
            Database database,
            string cleanLayer,
            List<string> explicitHandles)
        {
            List<string> handles = new List<string>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                if (explicitHandles != null && explicitHandles.Count > 0)
                {
                    for (int i = 0; i < explicitHandles.Count; i++)
                    {
                        ObjectId id = ResolveHandle(database, explicitHandles[i]);
                        if (id.IsNull || id.IsErased) continue;
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;
                        string h = SafeHandle(ent);
                        if (h.Length > 0 && !seen.ContainsKey(h) &&
                            (XDataIc.IsIsolated(ent) || Defaults.IsSameLayer(ent.Layer, cleanLayer)))
                        {
                            seen[h] = true;
                            handles.Add(h);
                        }
                    }
                }
                else
                {
                    BlockTable bt = (BlockTable)tr.GetObject(database.BlockTableId, OpenMode.ForRead);
                    BlockTableRecord ms = (BlockTableRecord)tr.GetObject(
                        bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    foreach (ObjectId id in ms)
                    {
                        if (id.IsNull || id.IsErased) continue;
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;
                        if (XDataIc.IsIsolated(ent) || Defaults.IsSameLayer(ent.Layer, cleanLayer))
                        {
                            string h = SafeHandle(ent);
                            if (h.Length > 0 && !seen.ContainsKey(h))
                            {
                                seen[h] = true;
                                handles.Add(h);
                            }
                        }
                    }
                }
                tr.Commit();
            }
            return handles;
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:926-1043 (restore transaction)
        private static ApplyRestoreOutcome ApplyRestoreTransaction(
            Database database,
            string cleanLayer,
            List<string> explicitHandles,
            bool ensureTargetLayerVisible)
        {
            ApplyRestoreOutcome outcome = new ApplyRestoreOutcome();
            bool hasFilter = explicitHandles != null && explicitHandles.Count > 0;
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                Dictionary<string, LayerTableRecord> tempUnlocked =
                    new Dictionary<string, LayerTableRecord>(StringComparer.OrdinalIgnoreCase);
                HashSetLike restoredLayerSet = new HashSetLike();
                LayerTableRecord cleanLtr = null;
                bool cleanWasOn = true;
                bool cleanWasLock = false;
                bool cleanWasFrozen = false;
                try
                {
                    LayerTable lt = (LayerTable)tr.GetObject(database.LayerTableId, OpenMode.ForRead);
                    BlockTable bt = (BlockTable)tr.GetObject(database.BlockTableId, OpenMode.ForRead);

                    if (lt.Has(cleanLayer))
                    {
                        cleanLtr = (LayerTableRecord)tr.GetObject(lt[cleanLayer], OpenMode.ForWrite);
                        cleanWasOn = !cleanLtr.IsOff;
                        cleanWasLock = cleanLtr.IsLocked;
                        cleanWasFrozen = cleanLtr.IsFrozen;
                        if (cleanLtr.IsFrozen) cleanLtr.IsFrozen = false;
                        cleanLtr.IsOff = false;
                        cleanLtr.IsLocked = false;
                    }

                    List<ObjectId> workIds = new List<ObjectId>();
                    if (hasFilter)
                    {
                        for (int i = 0; i < explicitHandles.Count; i++)
                        {
                            ObjectId id = ResolveHandle(database, explicitHandles[i]);
                            if (id.IsNull || id.IsErased)
                            {
                                outcome.FailedHandles.Add("MISS|" + explicitHandles[i]);
                                continue;
                            }
                            workIds.Add(id);
                        }
                    }
                    else
                    {
                        BlockTableRecord ms = (BlockTableRecord)tr.GetObject(
                            bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                        foreach (ObjectId id in ms)
                        {
                            if (id.IsNull || id.IsErased) continue;
                            Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (ent == null) continue;
                            if (XDataIc.IsIsolated(ent) || Defaults.IsSameLayer(ent.Layer, cleanLayer))
                            {
                                workIds.Add(id);
                            }
                        }
                    }

                    outcome.CandidateCount = workIds.Count;
                    for (int i = 0; i < workIds.Count; i++)
                    {
                        Entity ent = tr.GetObject(workIds[i], OpenMode.ForRead) as Entity;
                        if (ent == null)
                        {
                            outcome.FailedHandles.Add("NULL|" + i.ToString(CultureInfo.InvariantCulture));
                            continue;
                        }
                        string h = SafeHandle(ent);
                        try
                        {
                            if (XDataIc.IsIsolated(ent))
                            {
                                if (RestoreOneEntity(tr, database, lt, bt, ent, ensureTargetLayerVisible, tempUnlocked, restoredLayerSet))
                                {
                                    outcome.RestoredHandles.Add(h);
                                }
                                else
                                {
                                    outcome.FailedHandles.Add("RESTORE_FAIL|" + h);
                                }
                            }
                            else if (Defaults.IsSameLayer(ent.Layer, cleanLayer))
                            {
                                ent.UpgradeOpen();
                                ent.Layer = "0";
                                ent.Color = Color.FromColorIndex(ColorMethod.ByLayer, 256);
                                restoredLayerSet.Add("0");
                                outcome.FallbackHandles.Add(h);
                            }
                            else
                            {
                                outcome.SkippedCount++;
                            }
                        }
                        catch (Exception ex)
                        {
                            XDataIcInfo dbg = XDataIc.GetInfo(ent);
                            string dbgText = dbg == null ? "no-xdata" : ("lay=" + dbg.OriginalLayer + ",blk=" + dbg.OriginalBlock);
                            PluginLog.Warn("Task08CleanImpurity: restore failed for handle " + h + " (" + dbgText + "): " + ex.Message);
                            outcome.FailedHandles.Add("ERR|" + h);
                        }
                    }

                    if (!ensureTargetLayerVisible)
                    {
                        RelockSourceLayers(tempUnlocked);
                    }
                    else
                    {
                        outcome.UnlockedLayersCount = tempUnlocked.Count;
                    }

                    if (cleanLtr != null)
                    {
                        string f;
                        string t;
                        SwitchAwayFromLayerIfCurrent(tr, database, lt, cleanLayer, "0", out f, out t);
                        cleanLtr.IsLocked = cleanWasLock;
                        if (!IsLayerCurrent(tr, database, cleanLayer))
                        {
                            cleanLtr.IsOff = !cleanWasOn;
                            cleanLtr.IsFrozen = cleanWasFrozen;
                        }
                    }

                    outcome.RestoredLayers = restoredLayerSet.ToList();
                    tr.Commit();
                    outcome.Success = true;
                    return outcome;
                }
                catch (Exception ex)
                {
                    PluginLog.Exception("Task08CleanImpurity: restore transaction aborted", ex);
                    tr.Abort();
                    outcome.Success = false;
                    outcome.ErrorMessage = ex.Message;
                    return outcome;
                }
                finally
                {
                    if (!ensureTargetLayerVisible)
                    {
                        RelockSourceLayers(tempUnlocked);
                    }
                }
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:78-121 (ic:restore-one)
        private static bool RestoreOneEntity(
            Transaction tr,
            Database database,
            LayerTable lt,
            BlockTable bt,
            Entity entity,
            bool keepTargetUnlockedAndVisible,
            Dictionary<string, LayerTableRecord> tempUnlocked,
            HashSetLike restoredLayerSet)
        {
            XDataIcInfo info = ReadFullIcXData(entity);
            if (info == null) return false;

            string origLayer = string.IsNullOrEmpty(info.OriginalLayer) ? "0" : info.OriginalLayer;
            LayerTableRecord targetLtr = EnsureLayer(tr, lt, origLayer, false, false, false);
            if (targetLtr != null)
            {
                if (targetLtr.IsLocked)
                {
                    targetLtr.UpgradeOpen();
                    targetLtr.IsLocked = false;
                    if (!tempUnlocked.ContainsKey(origLayer))
                    {
                        tempUnlocked[origLayer] = targetLtr;
                    }
                }
                if (keepTargetUnlockedAndVisible)
                {
                    if (targetLtr.IsFrozen || targetLtr.IsOff || targetLtr.IsLocked)
                    {
                        targetLtr.UpgradeOpen();
                        if (targetLtr.IsFrozen) targetLtr.IsFrozen = false;
                        if (targetLtr.IsOff) targetLtr.IsOff = false;
                        if (targetLtr.IsLocked) targetLtr.IsLocked = false;
                    }
                }
            }

            entity.UpgradeOpen();
            if (entity is BlockReference &&
                !string.IsNullOrEmpty(info.OriginalBlock) &&
                bt.Has(info.OriginalBlock))
            {
                BlockReference br = (BlockReference)entity;
                br.BlockTableRecord = bt[info.OriginalBlock];
            }

            entity.Layer = origLayer;
            RestoreEntityColor(entity, info.Aci, info.TrueColor);
            StripIcXData(entity);

            if (entity is BlockReference)
            {
                BlockReference br = (BlockReference)entity;
                if (br.AttributeCollection != null)
                {
                    foreach (ObjectId attId in br.AttributeCollection)
                    {
                        if (attId.IsNull || attId.IsErased) continue;
                        AttributeReference ar = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                        if (ar != null && XDataIc.IsIsolated(ar))
                        {
                            RestoreOneEntity(tr, database, lt, bt, ar, keepTargetUnlockedAndVisible, tempUnlocked, restoredLayerSet);
                        }
                    }
                }
            }

            restoredLayerSet.Add(origLayer);
            return true;
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:21-42 (ic:get-xdata-info)
        private static XDataIcInfo ReadFullIcXData(DBObject target)
        {
            XDataIcInfo info = XDataIc.GetInfo(target);
            if (info == null) return null;

            // XDataIc.GetInfo currently puts strings[3] (originalBlock) into Timestamp for V2 records.
            if (string.Equals(info.Version, "V2", StringComparison.Ordinal) &&
                target is BlockReference &&
                string.IsNullOrEmpty(info.OriginalBlock))
            {
                ResultBuffer buffer = target.GetXDataForApplication(XDataIc.AppName);
                if (buffer != null)
                {
                    try
                    {
                        List<string> strings = new List<string>();
                        foreach (TypedValue tv in buffer.AsArray())
                        {
                            if (tv.TypeCode == 1000)
                            {
                                strings.Add(tv.Value == null ? "" : Convert.ToString(tv.Value, CultureInfo.InvariantCulture));
                            }
                        }
                        if (strings.Count >= 4)
                        {
                            info.OriginalBlock = strings[3];
                        }
                    }
                    catch (Exception ex)
                    {
                        PluginLog.Warn("Task08CleanImpurity: unable to read original block XData: " + ex.Message);
                    }
                    finally
                    {
                        buffer.Dispose();
                    }
                }
            }
            return info;
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:100-112 (color restore)
        private static void RestoreEntityColor(Entity entity, int origAci, int origTc)
        {
            if (origTc >= 0)
            {
                byte r = (byte)((origTc >> 16) & 0xFF);
                byte g = (byte)((origTc >> 8) & 0xFF);
                byte b = (byte)(origTc & 0xFF);
                entity.Color = Color.FromRgb(r, g, b);
            }
            else if (origAci >= 0 && origAci <= 255)
            {
                entity.Color = Color.FromColorIndex(ColorMethod.ByAci, (short)origAci);
            }
            else
            {
                entity.Color = Color.FromColorIndex(ColorMethod.ByLayer, 256);
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:98-100 (remove CADPLUGIN_IC XData)
        private static void StripIcXData(DBObject target)
        {
            ResultBuffer oldBuffer = target.XData;
            if (oldBuffer == null) return;
            try
            {
                List<TypedValue> kept = new List<TypedValue>();
                bool hasOurApp = false;
                bool skipping = false;
                TypedValue[] vals = oldBuffer.AsArray();
                for (int i = 0; i < vals.Length; i++)
                {
                    TypedValue tv = vals[i];
                    if (tv.TypeCode == 1001)
                    {
                        string app = tv.Value == null ? "" : Convert.ToString(tv.Value, CultureInfo.InvariantCulture);
                        skipping = string.Equals(app, XDataIc.AppName, StringComparison.OrdinalIgnoreCase);
                        if (skipping) hasOurApp = true;
                    }
                    if (!skipping) kept.Add(tv);
                }
                if (hasOurApp)
                {
                    kept.Add(new TypedValue(1001, XDataIc.AppName));
                    target.XData = new ResultBuffer(kept.ToArray());
                }
            }
            finally
            {
                oldBuffer.Dispose();
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:67-76 (Dimension color override)
        private static void ApplyDimensionColorIfNeeded(Entity entity, Color color)
        {
            Dimension dim = entity as Dimension;
            if (dim == null) return;
            try
            {
                dim.Dimclrd = color;
                dim.Dimclre = color;
                dim.Dimclrt = color;
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: dimension color update failed: " + ex.Message);
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:210-241 (CLAYER guard)
        private static bool SwitchAwayFromLayerIfCurrent(
            Transaction tr,
            Database database,
            LayerTable lt,
            string avoidLayer,
            string preferredSafeLayer,
            out string switchedFrom,
            out string switchedTo)
        {
            switchedFrom = "";
            switchedTo = "";
            if (!IsLayerCurrent(tr, database, avoidLayer)) return false;

            string safe = string.IsNullOrEmpty(preferredSafeLayer) || !lt.Has(preferredSafeLayer)
                ? "0"
                : preferredSafeLayer;
            LayerTableRecord safeLtr = EnsureLayer(tr, lt, safe, true, true, false);
            if (safeLtr != null)
            {
                database.Clayer = safeLtr.ObjectId;
            }
            if (IsLayerCurrent(tr, database, avoidLayer))
            {
                LayerTableRecord zeroLtr = EnsureLayer(tr, lt, "0", true, true, false);
                if (zeroLtr != null)
                {
                    database.Clayer = zeroLtr.ObjectId;
                    safe = "0";
                }
            }
            switchedFrom = avoidLayer;
            switchedTo = safe;
            return true;
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:218 (current layer check)
        private static bool IsLayerCurrent(Transaction tr, Database database, string layerName)
        {
            try
            {
                ObjectId clayerId = database.Clayer;
                if (clayerId.IsNull || clayerId.IsErased) return false;
                LayerTableRecord cur = (LayerTableRecord)tr.GetObject(clayerId, OpenMode.ForRead);
                return Defaults.IsSameLayer(cur.Name, layerName);
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: current layer check failed: " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:424-441 (post-task CLAYER safety)
        private static void EnsureSafeCurrentLayerAfterTask(Database database, string cleanLayer, string safeLayer)
        {
            try
            {
                using (Transaction tr = database.TransactionManager.StartTransaction())
                {
                    LayerTable lt = (LayerTable)tr.GetObject(database.LayerTableId, OpenMode.ForRead);
                    string f;
                    string t;
                    SwitchAwayFromLayerIfCurrent(tr, database, lt, cleanLayer, safeLayer, out f, out t);
                    tr.Commit();
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: post-task CLAYER guard failed: " + ex.Message);
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:939-947 (ic:restore-layer-state)
        private static void RestoreCleanLayerVisibility(
            Database database,
            string cleanLayer,
            bool savedOn,
            bool savedLock,
            bool savedFrozen)
        {
            try
            {
                using (Transaction tr = database.TransactionManager.StartTransaction())
                {
                    LayerTable lt = (LayerTable)tr.GetObject(database.LayerTableId, OpenMode.ForRead);
                    if (lt.Has(cleanLayer))
                    {
                        LayerTableRecord ltr = (LayerTableRecord)tr.GetObject(lt[cleanLayer], OpenMode.ForWrite);
                        ltr.IsLocked = savedLock;
                        if (!IsLayerCurrent(tr, database, cleanLayer))
                        {
                            ltr.IsOff = !savedOn;
                            ltr.IsFrozen = savedFrozen;
                        }
                    }
                    tr.Commit();
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: failed restoring clean layer state: " + ex.Message);
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:210-217 (ensure layer helper)
        private static LayerTableRecord EnsureLayer(
            Transaction tr,
            LayerTable lt,
            string layerName,
            bool thaw,
            bool turnOn,
            bool unlock)
        {
            LayerTableRecord ltr;
            if (!lt.Has(layerName))
            {
                lt.UpgradeOpen();
                ltr = new LayerTableRecord();
                ltr.Name = layerName;
                lt.Add(ltr);
                tr.AddNewlyCreatedDBObject(ltr, true);
            }
            else
            {
                ltr = (LayerTableRecord)tr.GetObject(lt[layerName], OpenMode.ForRead);
            }
            if ((thaw && ltr.IsFrozen) || (turnOn && ltr.IsOff) || (unlock && ltr.IsLocked))
            {
                ltr.UpgradeOpen();
                if (thaw && ltr.IsFrozen) ltr.IsFrozen = false;
                if (turnOn && ltr.IsOff) ltr.IsOff = false;
                if (unlock && ltr.IsLocked) ltr.IsLocked = false;
            }
            return ltr;
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:243-257 (ic:ensure-src-unlocked)
        private static void EnsureSourceLayerUnlocked(
            Transaction tr,
            LayerTable lt,
            string layerName,
            string cleanLayer,
            Dictionary<string, LayerTableRecord> unlockedSrc)
        {
            if (string.IsNullOrEmpty(layerName) || Defaults.IsSameLayer(layerName, cleanLayer)) return;
            if (unlockedSrc.ContainsKey(layerName) || !lt.Has(layerName)) return;
            LayerTableRecord ltr = (LayerTableRecord)tr.GetObject(lt[layerName], OpenMode.ForRead);
            if (ltr.IsLocked)
            {
                ltr.UpgradeOpen();
                ltr.IsLocked = false;
                unlockedSrc[layerName] = ltr;
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:341-343 (re-lock unlocked source layers)
        private static void RelockSourceLayers(Dictionary<string, LayerTableRecord> unlockedSrc)
        {
            if (unlockedSrc == null || unlockedSrc.Count == 0) return;
            foreach (KeyValuePair<string, LayerTableRecord> kv in unlockedSrc)
            {
                try
                {
                    kv.Value.UpgradeOpen();
                    kv.Value.IsLocked = true;
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("Task08CleanImpurity: unable to re-lock layer '" + kv.Key + "': " + ex.Message);
                }
            }
            unlockedSrc.Clear();
        }

        private sealed class HashSetLike
        {
            private readonly List<string> _items = new List<string>();
            private readonly Dictionary<string, bool> _seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            // V2 Source: src/impurity_cleanup_cad.py:459 (ordered unique layer names)
            public void Add(string value)
            {
                if (string.IsNullOrEmpty(value) || _seen.ContainsKey(value)) return;
                _seen[value] = true;
                _items.Add(value);
            }

            // V2 Source: src/impurity_cleanup_cad.py:459 (ordered unique layer names)
            public List<string> ToList()
            {
                return new List<string>(_items);
            }
        }
    }
}
