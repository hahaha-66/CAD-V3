using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task03Cut
    {
        // V2 Source: src/autocut_sel.py:797-838 (selection orchestration: non-interactive vs 3-step interactive)
        private static bool ResolveInputs(
            Editor editor,
            Database database,
            QgRunOptions opts,
            string cleanLayer,
            string cutLayer,
            List<string> logs,
            out List<string> selectedHandles,
            out TieRefInfo tieRef,
            out bool canceled)
        {
            selectedHandles = new List<string>();
            tieRef = new TieRefInfo();
            canceled = false;

            if (!opts.Interactive)
            {
                selectedHandles = NormalizeHandleList(opts.Handles);
                if (selectedHandles.Count == 0)
                {
                    AddLog(logs, "非交互模式未提供目标句柄列表。");
                    return false;
                }
                string refHandle = (opts.ReferenceTieHandle ?? "").Trim().ToUpperInvariant();
                if (refHandle.Length > 0)
                {
                    if (!TryReadTieRefByHandle(database, refHandle, cleanLayer, opts.ExcludedLayers, out tieRef))
                    {
                        AddLog(logs, "找不到或无法读取参考切割线句柄：" + refHandle);
                        return false;
                    }
                    return true;
                }
                if (opts.HasTieColor || opts.TieColor > 0 || opts.TieTrueColor > 0)
                {
                    tieRef.Handle = "";
                    tieRef.RawColor = opts.TieColor;
                    tieRef.EffColor = opts.TieColor;
                    tieRef.TrueColor = opts.TieTrueColor > 0 ? opts.TieTrueColor : 0;
                    tieRef.Type = "COLOR_FILTER";
                    return true;
                }
                AddLog(logs, "非交互模式需指定 ReferenceTieHandle 或 TieColor。");
                return false;
            }

            List<string> extraExcl = new List<string>();
            if (!string.IsNullOrEmpty(cutLayer)) extraExcl.Add(cutLayer);
            if (opts.ExcludedLayers != null) extraExcl.AddRange(opts.ExcludedLayers);
            SelectionFilter excludeFilter =
                LayerFilter.CreateExcludeSelectionFilter(cleanLayer, extraExcl);

            // Step 1: pick color baseline objects
            CadSelectionGuard.ClearImpliedSelection(editor);
            PromptSelectionOptions opt1 = CadSelectionGuard.CreateSelectionOptions(
                "【手动选图切割 第1步/共3步】请点选基准图形确定颜色（Shift+点击可取消已选），选完按【回车/空格】下一步: ",
                "请从基准图形中移除: ");
            PromptSelectionResult res1 = excludeFilter != null
                ? editor.GetSelection(opt1, excludeFilter)
                : editor.GetSelection(opt1);
            if (res1.Status == PromptStatus.Cancel)
            {
                canceled = true;
                return false;
            }
            if (res1.Status != PromptStatus.OK || res1.Value == null || res1.Value.Count == 0)
            {
                canceled = true;
                return false;
            }

            List<CutColorKey> baseColors = new List<CutColorKey>();
            Dictionary<CutColorKey, bool> colorSet = new Dictionary<CutColorKey, bool>();
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                LayerFilter lf = new LayerFilter(tr, database, cleanLayer, extraExcl);
                ObjectId[] ids1 = res1.Value.GetObjectIds();
                for (int i = 0; i < ids1.Length; i++)
                {
                    Entity ent = tr.GetObject(ids1[i], OpenMode.ForRead) as Entity;
                    if (ent == null || lf.IsEntityBlocked(ent)) continue;
                    int eff = ResolveEffectiveColor(ent, lf, 0, null);
                    int tc = ResolveTrueColor(ent, lf, null);
                    CutColorKey ck = new CutColorKey(eff, tc);
                    if (!colorSet.ContainsKey(ck))
                    {
                        colorSet[ck] = true;
                        baseColors.Add(ck);
                    }
                }
                tr.Commit();
            }
            if (baseColors.Count == 0)
            {
                canceled = true;
                return false;
            }

            // Step 2: pick reference cut line (confirm with Enter/Space; supports nested entities)
            bool hasTieRef = false;
            ObjectId hlId = ObjectId.Null;
            try
            {
                while (true)
                {
                    CadSelectionGuard.ClearImpliedSelection(editor);
                    PromptNestedEntityOptions opt2 = new PromptNestedEntityOptions(hasTieRef
                        ? "\n已选中参考切割线（继续点选可更换），按【回车/空格】确认进入框选区域（Esc 取消）: "
                        : "\n【手动选图切割 第2步/共3步】请点选一条参考切割线（直线或开放多段线），选完按【回车/空格】确认下一步（Esc 取消）: ");
                    opt2.AllowNone = true;
                    PromptNestedEntityResult res2 = editor.GetNestedEntity(opt2);
                    if (res2.Status == PromptStatus.Cancel) { canceled = true; return false; }
                    if (res2.Status == PromptStatus.None)
                    {
                        if (hasTieRef) break;
                        PluginLog.CadMessage("尚未选择参考切割线，请先点选一条参考切割线（按 Esc 取消）。");
                        continue;
                    }
                    if (res2.Status != PromptStatus.OK || res2.ObjectId.IsNull || res2.ObjectId.IsErased) continue;
                    ObjectId[] containers = res2.GetContainers();
                    TieRefInfo cand;
                    bool geomOk;
                    if (!TryReadTieRefByObjectId(database, res2.ObjectId, containers, cleanLayer, opts.ExcludedLayers, out cand, out geomOk))
                    {
                        PluginLog.CadMessage("选中的对象位于锁定/关闭/隔离层或无法读取，请重新点选。");
                        continue;
                    }
                    if (!geomOk)
                    {
                        PluginLog.CadMessage("选中的对象不是有效的参考切割线（仅支持直线、圆弧或开放多段线），请重新点选。");
                        continue;
                    }
                    ObjectId nextHl = (containers != null && containers.Length > 0) ? containers[containers.Length - 1] : res2.ObjectId;
                    if (!hlId.IsNull && hlId != nextHl) SetRefHighlight(database, hlId, false);
                    hlId = nextHl;
                    SetRefHighlight(database, hlId, true);
                    tieRef = cand;
                    hasTieRef = true;
                }
            }
            finally
            {
                if (!hlId.IsNull) SetRefHighlight(database, hlId, false);
            }

            // Step 3: box-select target region matching Step 1 colors
            CadSelectionGuard.ClearImpliedSelection(editor);
            PromptSelectionOptions opt3 = CadSelectionGuard.CreateSelectionOptions(
                "【手动选图切割 第3步/共3步】请框选要切割的图形区域，框选完成后按【回车/空格】确认执行（Esc 取消）: ",
                "请从区域中移除图形: ");
            PromptSelectionResult res3 = excludeFilter != null
                ? editor.GetSelection(opt3, excludeFilter)
                : editor.GetSelection(opt3);
            if (res3.Status == PromptStatus.Cancel)
            {
                canceled = true;
                return false;
            }
            if (res3.Status != PromptStatus.OK || res3.Value == null || res3.Value.Count == 0)
            {
                canceled = true;
                return false;
            }
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                LayerFilter lf = new LayerFilter(tr, database, cleanLayer, extraExcl);
                ObjectId[] ids3 = res3.Value.GetObjectIds();
                for (int i = 0; i < ids3.Length; i++)
                {
                    Entity ent = tr.GetObject(ids3[i], OpenMode.ForRead) as Entity;
                    if (ent == null || lf.IsEntityBlocked(ent)) continue;
                    if (!(ent is Polyline) && !(ent is Polyline2d) && !(ent is Circle)) continue;
                    int eff = ResolveEffectiveColor(ent, lf, 0, null);
                    int tc = ResolveTrueColor(ent, lf, null);
                    CutColorKey ck = new CutColorKey(eff, tc);
                    CutColorKey ckAci = new CutColorKey(eff, 0);
                    if (colorSet.ContainsKey(ck) || (tc == 0 && colorSet.ContainsKey(ckAci)))
                    {
                        string h = SafeHandle(ent);
                        if (h.Length > 0 && !selectedHandles.Contains(h)) selectedHandles.Add(h);
                    }
                }
                tr.Commit();
            }
            if (selectedHandles.Count == 0)
            {
                AddLog(logs, "框选区域内没有同色可切的闭合多段线或圆，本次未修改图纸。");
                canceled = true;
                return false;
            }
            PluginLog.CadRunning();
            return true;
        }

        // V2 Source: src/autocut_sel_pick.py:210-250 (read_tie handle lookup)
        private static bool TryReadTieRefByHandle(
            Database database,
            string handleHex,
            string cleanLayer,
            IList<string> excludedLayers,
            out TieRefInfo tieRef)
        {
            tieRef = new TieRefInfo();
            ObjectId oid;
            if (!TryResolveObjectId(database, handleHex, out oid)) return false;
            bool geomOk;
            return TryReadTieRefByObjectId(database, oid, null, cleanLayer, excludedLayers, out tieRef, out geomOk);
        }

        private static void SetRefHighlight(Database db, ObjectId id, bool on)
        {
            if (id.IsNull || id.IsErased) return;
            try
            {
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    Entity e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (e != null) { if (on) e.Highlight(); else e.Unhighlight(); }
                    tr.Commit();
                }
            }
            catch (Exception ex) { PluginLog.Warn("Task03Cut: ref highlight failed: " + ex.Message); }
        }

        // V2 Source: src/autocut_sel_pick.py:210-250 + src/autocut_sel_lisp.py:242-270 (acut:tieeff / acut:tietc)
        private static bool TryReadTieRefByObjectId(
            Database database,
            ObjectId oid,
            ObjectId[] containers,
            string cleanLayer,
            IList<string> excludedLayers,
            out TieRefInfo tieRef,
            out bool geomOk)
        {
            tieRef = new TieRefInfo();
            geomOk = false;
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                LayerFilter lf = new LayerFilter(tr, database, cleanLayer, excludedLayers);
                Entity ent = tr.GetObject(oid, OpenMode.ForRead) as Entity;
                if (ent == null || lf.IsEntityBlocked(ent))
                {
                    tr.Commit();
                    return false;
                }
                if (containers != null && containers.Length > 0)
                {
                    for (int ci = 0; ci < containers.Length; ci++)
                    {
                        if (containers[ci].IsNull || containers[ci].IsErased) continue;
                        Entity container = tr.GetObject(containers[ci], OpenMode.ForRead) as Entity;
                        if (container != null && lf.IsEntityBlocked(container))
                        {
                            tr.Commit();
                            return false;
                        }
                    }
                }
                Polyline pl = ent as Polyline;
                Polyline2d pl2d = ent as Polyline2d;
                geomOk = (ent is Line) || (ent is Arc) ||
                    (pl != null && !pl.Closed) ||
                    (pl2d != null && !pl2d.Closed);
                int parentEff = 0;
                int parentTc = 0;
                if (containers != null && containers.Length > 0 && ent.ColorIndex == 0)
                {
                    for (int i = 0; i < containers.Length; i++)
                    {
                        if (containers[i].IsNull || containers[i].IsErased) continue;
                        Entity p = tr.GetObject(containers[i], OpenMode.ForRead) as Entity;
                        if (p == null) continue;
                        if (p.ColorIndex != 0)
                        {
                            parentEff = ResolveEffectiveColor(p, lf, 0, null);
                            parentTc = ResolveTrueColor(p, lf, null);
                            break;
                        }
                    }
                }
                tieRef.Handle = SafeHandle(ent);
                tieRef.RawColor = ent.ColorIndex;
                tieRef.EffColor = ResolveEffectiveColor(ent, lf, parentEff, null);
                int tc = ResolveTrueColor(ent, lf, null);
                tieRef.TrueColor = (tc == 0 && ent.ColorIndex == 0) ? parentTc : tc;
                tieRef.Type = ent.GetRXClass().DxfName ?? "";
                tr.Commit();
                return true;
            }
        }
    }
}
