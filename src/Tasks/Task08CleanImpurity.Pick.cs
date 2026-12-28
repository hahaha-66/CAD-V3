using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using PureCS.Contracts;
using PureCS.Core.Impurity;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task08CleanImpurity
    {
        private sealed class InteractivePickState
        {
            public List<string> SampleHandles;
            public List<string> RegionHandles;
            public List<string> PickedHandles;
            public List<string> AutoMatchedHandles;
            public List<string> FeatureKeys;

            // V2 Source: src/impurity_cleanup_cad.py:124-169 (parse_scan_meta)
            public InteractivePickState()
            {
                SampleHandles = new List<string>();
                RegionHandles = new List<string>();
                PickedHandles = new List<string>();
                AutoMatchedHandles = new List<string>();
                FeatureKeys = new List<string>();
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:124-404 (build_pick_and_scan_lisp)
        private static InteractivePickState PickSamplesAndRegion(
            Document document,
            Database database,
            string cleanLayer,
            List<string> extraExcluded,
            bool manualKeep,
            out bool canceled,
            out string errorMessage)
        {
            canceled = false;
            errorMessage = "";
            InteractivePickState state = new InteractivePickState();
            Editor editor = document.Editor;
            if (editor == null)
            {
                errorMessage = "AutoCAD 编辑器不可用。";
                return state;
            }

            SelectionFilter excludeFilter = BuildExcludeLayerFilter(cleanLayer, extraExcluded);
            List<ObjectId> highlighted = new List<ObjectId>();

            try
            {
                CadSelectionGuard.ClearImpliedSelection(editor);
                PromptSelectionOptions step1Opts = CadSelectionGuard.CreateSelectionOptions(
                    manualKeep
                        ? "【一键净图隔离 第1步/共3步】请点选/框选 1 个或多个【特征样本】对象（按图层+实际颜色+图元类型匹配，Shift+点击取消），选完按【回车/空格】进入框选范围: "
                        : "【一键净图隔离 第1步/共2步】请点选/框选要【保留】的对象（只保留选中的对象，点选即高亮核对，Shift+点击可取消已选），选完按【回车/空格】进入框选区域: ");

                PromptSelectionResult step1Res = editor.GetSelection(step1Opts, excludeFilter);
                if (step1Res.Status == PromptStatus.Cancel || step1Res.Status == PromptStatus.None)
                {
                    canceled = true;
                    return state;
                }
                if (step1Res.Status != PromptStatus.OK || step1Res.Value == null || step1Res.Value.Count == 0)
                {
                    canceled = true;
                    return state;
                }

                using (Transaction tr = database.TransactionManager.StartTransaction())
                {
                    LayerFilter filter = new LayerFilter(tr, database, cleanLayer, extraExcluded);
                    ObjectId[] ids = step1Res.Value.GetObjectIds();
                    for (int i = 0; i < ids.Length; i++)
                    {
                        ObjectId id = ids[i];
                        if (id.IsNull || id.IsErased) continue;
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null || filter.IsEntityBlocked(ent)) continue;
                        string h = SafeHandle(ent);
                        if (h.Length == 0 || state.SampleHandles.Contains(h)) continue;
                        state.SampleHandles.Add(h);
                        SafeHighlight(ent, true);
                        highlighted.Add(id);
                    }
                    tr.Commit();
                }

                if (state.SampleHandles.Count == 0)
                {
                    canceled = true;
                    return state;
                }

                CadSelectionGuard.ClearImpliedSelection(editor);
                PromptSelectionOptions step2Opts = CadSelectionGuard.CreateSelectionOptions(
                    manualKeep
                        ? "【一键净图隔离 第2步/共3步】样本已高亮；请框选要净图的局部图形区域，按【回车/空格】自动选出匹配图形（Esc 取消）: "
                        : "【一键净图隔离 第2步/共2步】待保留对象已高亮显示供核对；请框选要净图的局部图形区域，框选完成后按【回车/空格】确认执行（Esc 取消）: ");

                PromptSelectionResult step2Res = editor.GetSelection(step2Opts, excludeFilter);
                UnhighlightIds(database, highlighted);
                highlighted.Clear();

                if (step2Res.Status == PromptStatus.Cancel || step2Res.Status == PromptStatus.None)
                {
                    canceled = true;
                    return state;
                }
                if (step2Res.Status != PromptStatus.OK || step2Res.Value == null || step2Res.Value.Count == 0)
                {
                    canceled = true;
                    return state;
                }

                Dictionary<string, bool> regionSeen = new Dictionary<string, bool>(StringComparer.Ordinal);
                using (Transaction tr = database.TransactionManager.StartTransaction())
                {
                    LayerFilter filter = new LayerFilter(tr, database, cleanLayer, extraExcluded);
                    ObjectId[] ids = step2Res.Value.GetObjectIds();
                    for (int i = 0; i < ids.Length; i++)
                    {
                        ObjectId id = ids[i];
                        if (id.IsNull || id.IsErased) continue;
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;
                        string h = SafeHandle(ent);
                        if (h.Length == 0 || XDataIc.IsIsolated(ent)) continue;
                        if (!filter.IsLayerBlocked(ent.Layer) && !regionSeen.ContainsKey(h))
                        {
                            regionSeen[h] = true;
                            state.RegionHandles.Add(h);
                        }
                    }
                    tr.Commit();
                }

                for (int i = 0; i < state.SampleHandles.Count; i++)
                {
                    string h = state.SampleHandles[i];
                    if (!regionSeen.ContainsKey(h))
                    {
                        regionSeen[h] = true;
                        state.RegionHandles.Add(h);
                    }
                }

                if (!manualKeep)
                {
                    state.PickedHandles = new List<string>(state.SampleHandles);
                    return state;
                }

                List<ImpurityRawEntity> scanRows = ScanEntitiesForImpurity(
                    database, cleanLayer, extraExcluded, state.RegionHandles, state.SampleHandles, true);
                ImpurityFeatureMatchResult matched = ImpurityText.MatchEntitiesByFeature(
                    scanRows, state.SampleHandles, cleanLayer);
                state.FeatureKeys = matched.FeatureKeys;
                state.AutoMatchedHandles = matched.MatchedHandles;

                Dictionary<string, bool> keepSet = new Dictionary<string, bool>(StringComparer.Ordinal);
                List<string> keepOrder = new List<string>();
                for (int i = 0; i < matched.MatchedHandles.Count; i++)
                {
                    string h = matched.MatchedHandles[i];
                    if (!keepSet.ContainsKey(h))
                    {
                        keepSet[h] = true;
                        keepOrder.Add(h);
                        ObjectId id = ResolveHandle(database, h);
                        if (!id.IsNull && !id.IsErased)
                        {
                            highlighted.Add(id);
                        }
                    }
                }
                HighlightIds(database, highlighted, true);

                PluginLog.CadMessage(
                    editor,
                    "自动匹配完成：框选范围内已选中 " +
                    keepOrder.Count.ToString(CultureInfo.InvariantCulture) +
                    " 个匹配对象（样本特征 " +
                    state.FeatureKeys.Count.ToString(CultureInfo.InvariantCulture) + " 类）。");

                bool toggleLoop = true;
                while (toggleLoop)
                {
                    CadSelectionGuard.ClearImpliedSelection(editor);
                    PromptEntityOptions peo = new PromptEntityOptions(
                        "\n【一键净图隔离 第3步/共3步】当前已选 " +
                        keepOrder.Count.ToString(CultureInfo.InvariantCulture) +
                        " 个对象：鼠标左键直接点击图形切换【选中/取消】，按【回车/空格】去除未选对象（Esc 取消）: ");
                    peo.AllowNone = true;
                    PromptEntityResult per = editor.GetEntity(peo);
                    if (per.Status == PromptStatus.Cancel)
                    {
                        canceled = true;
                        return state;
                    }
                    if (per.Status == PromptStatus.None)
                    {
                        toggleLoop = false;
                        break;
                    }
                    if (per.Status != PromptStatus.OK || per.ObjectId.IsNull || per.ObjectId.IsErased)
                    {
                        continue;
                    }

                    using (Transaction tr = database.TransactionManager.StartTransaction())
                    {
                        LayerFilter filter = new LayerFilter(tr, database, cleanLayer, extraExcluded);
                        Entity ent = tr.GetObject(per.ObjectId, OpenMode.ForRead) as Entity;
                        if (ent != null)
                        {
                            string h = SafeHandle(ent);
                            if (Defaults.IsSameLayer(ent.Layer, cleanLayer) || XDataIc.IsIsolated(ent))
                            {
                                PluginLog.CadMessage(editor, "  [提示] 已跳过隔离层对象。");
                            }
                            else if (filter.IsLayerBlocked(ent.Layer))
                            {
                                PluginLog.CadMessage(editor, "  [提示] 已跳过锁定/不可用层对象。");
                            }
                            else if (h.Length > 0 && keepSet.ContainsKey(h))
                            {
                                keepSet.Remove(h);
                                keepOrder.Remove(h);
                                SafeHighlight(ent, false);
                                highlighted.Remove(per.ObjectId);
                                PluginLog.CadMessage(
                                    editor,
                                    "已移除（当前共选 " +
                                    keepOrder.Count.ToString(CultureInfo.InvariantCulture) +
                                    " 个，继续点选或按回车完成）");
                            }
                            else if (h.Length > 0)
                            {
                                keepSet[h] = true;
                                keepOrder.Add(h);
                                if (!regionSeen.ContainsKey(h))
                                {
                                    regionSeen[h] = true;
                                    state.RegionHandles.Add(h);
                                }
                                SafeHighlight(ent, true);
                                highlighted.Add(per.ObjectId);
                                PluginLog.CadMessage(
                                    editor,
                                    "已加入（当前共选 " +
                                    keepOrder.Count.ToString(CultureInfo.InvariantCulture) +
                                    " 个，继续点选或按回车完成）");
                            }
                        }
                        tr.Commit();
                    }
                }

                state.PickedHandles = keepOrder;
                return state;
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task08CleanImpurity: interactive pick failed", ex);
                errorMessage = "交互选图失败：" + ex.Message;
                return state;
            }
            finally
            {
                UnhighlightIds(database, highlighted);
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:926-1043 (build_restore_selected_lisp pick)
        private static List<string> PickRestoreEntities(
            Document document,
            Database database,
            string cleanLayer,
            out bool canceled,
            out string errorMessage)
        {
            canceled = false;
            errorMessage = "";
            List<string> result = new List<string>();
            Editor editor = document.Editor;
            if (editor == null)
            {
                errorMessage = "AutoCAD 编辑器不可用。";
                return result;
            }

            bool savedOn = true;
            bool savedLock = false;
            bool savedFrozen = false;
            bool touchedLayer = false;

            try
            {
                using (Transaction tr = database.TransactionManager.StartTransaction())
                {
                    LayerTable lt = (LayerTable)tr.GetObject(database.LayerTableId, OpenMode.ForRead);
                    if (lt.Has(cleanLayer))
                    {
                        LayerTableRecord ltr = (LayerTableRecord)tr.GetObject(lt[cleanLayer], OpenMode.ForWrite);
                        savedOn = !ltr.IsOff;
                        savedLock = ltr.IsLocked;
                        savedFrozen = ltr.IsFrozen;
                        ltr.IsFrozen = false;
                        ltr.IsOff = false;
                        ltr.IsLocked = false;
                        touchedLayer = true;
                    }
                    tr.Commit();
                }
                if (touchedLayer)
                {
                    try
                    {
                        editor.Regen();
                    }
                    catch (Exception ex)
                    {
                        PluginLog.Warn("Task08CleanImpurity: regen before restore pick failed: " + ex.Message);
                    }
                }

                CadSelectionGuard.ClearImpliedSelection(editor);
                PromptSelectionOptions selOpts = CadSelectionGuard.CreateSelectionOptions(
                    "【恢复隔离对象】请点选/框选要恢复的对象（仅恢复选中的对象），按【回车/空格】确认，按 Esc 取消: ");
                PromptSelectionResult selRes = editor.GetSelection(selOpts);
                if (selRes.Status == PromptStatus.Cancel || selRes.Status == PromptStatus.None)
                {
                    canceled = true;
                    return result;
                }
                if (selRes.Status != PromptStatus.OK || selRes.Value == null)
                {
                    canceled = true;
                    return result;
                }

                Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
                using (Transaction tr = database.TransactionManager.StartTransaction())
                {
                    ObjectId[] ids = selRes.Value.GetObjectIds();
                    for (int i = 0; i < ids.Length; i++)
                    {
                        ObjectId id = ids[i];
                        if (id.IsNull || id.IsErased) continue;
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;
                        string h = SafeHandle(ent);
                        if (h.Length > 0 && !seen.ContainsKey(h))
                        {
                            seen[h] = true;
                            result.Add(h);
                        }
                    }
                    tr.Commit();
                }
                return result;
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task08CleanImpurity: restore pick failed", ex);
                errorMessage = "恢复选图失败：" + ex.Message;
                return result;
            }
            finally
            {
                if (touchedLayer)
                {
                    RestoreCleanLayerVisibility(database, cleanLayer, savedOn, savedLock, savedFrozen);
                }
            }
        }

        // V2 Source: src/cad_runtime.py:424-441 (lisp_ssget_exclude_layer_filter)
        private static SelectionFilter BuildExcludeLayerFilter(string cleanLayer, List<string> extraExcluded)
        {
            List<string> excluded = LayerFilter.ExcludedLayers(cleanLayer, extraExcluded);
            if (excluded.Count == 0) return null;
            List<TypedValue> values = new List<TypedValue>();
            values.Add(new TypedValue((int)DxfCode.Operator, "<NOT"));
            values.Add(new TypedValue((int)DxfCode.LayerName, string.Join(",", excluded.ToArray())));
            values.Add(new TypedValue((int)DxfCode.Operator, "NOT>"));
            return new SelectionFilter(values.ToArray());
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:293-330 (highlight helpers)
        private static void HighlightIds(Database database, List<ObjectId> ids, bool highlight)
        {
            if (ids == null || ids.Count == 0) return;
            try
            {
                using (Transaction tr = database.TransactionManager.StartTransaction())
                {
                    for (int i = 0; i < ids.Count; i++)
                    {
                        if (ids[i].IsNull || ids[i].IsErased) continue;
                        Entity ent = tr.GetObject(ids[i], OpenMode.ForRead) as Entity;
                        if (ent != null) SafeHighlight(ent, highlight);
                    }
                    tr.Commit();
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: highlight update failed: " + ex.Message);
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:293-330 (unhighlight helper)
        private static void UnhighlightIds(Database database, List<ObjectId> ids)
        {
            HighlightIds(database, ids, false);
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:293-330 (safe entity highlight)
        private static void SafeHighlight(Entity entity, bool highlight)
        {
            try
            {
                if (highlight) entity.Highlight();
                else entity.Unhighlight();
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: entity highlight toggle failed: " + ex.Message);
            }
        }
    }
}
