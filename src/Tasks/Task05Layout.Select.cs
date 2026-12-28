using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using PureCS.Contracts;
using PureCS.Core.Align;
using PureCS.Core.Layout;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task05Layout
    {
        // V2 Source: src/layout_cad.py:67-189 (selection_lisp) + autocut_layout_align_steps.py:114-243
        private static PbPickResult CollectInteractiveSelection(
            Document document,
            string cleanLayer,
            string layoutLayer,
            string frameLayer,
            List<string> extraExcluded)
        {
            PbPickResult pick = new PbPickResult();
            Editor editor = document.Editor;
            if (editor == null)
            {
                pick.Message = "【排版对齐】AutoCAD 编辑器不可用。";
                return pick;
            }

            List<string> excluded = BuildSelectionExcludeLayers(
                cleanLayer, layoutLayer, frameLayer, extraExcluded);
            SelectionFilter excludeFilter = BuildSelectionExcludeFilter(excluded);

            CadSelectionGuard.ClearImpliedSelection(editor);
            PromptSelectionOptions selOpts = CadSelectionGuard.CreateSelectionOptions(
                "【排版对齐】请框选要排版的闭合图形区域，框选完成后按【回车/空格】确认执行（Esc 取消）: ",
                "请从区域中移除图形: ");

            PromptSelectionResult psr = excludeFilter != null
                ? editor.GetSelection(selOpts, excludeFilter)
                : editor.GetSelection(selOpts);
            if (psr.Status == PromptStatus.Cancel)
            {
                pick.Canceled = true;
                pick.Message = "【排版对齐】已取消，图纸未修改。";
                return pick;
            }
            if (psr.Status != PromptStatus.OK || psr.Value == null ||
                psr.Value.Count == 0)
            {
                pick.Success = true;
                pick.Message = "【排版对齐】未框选到任何有效图形，图纸未修改。";
                return pick;
            }

            ObjectId[] ids = psr.Value.GetObjectIds();
            if (ids == null || ids.Length == 0)
            {
                pick.Success = true;
                pick.Message = "【排版对齐】未框选到任何有效图形，图纸未修改。";
                return pick;
            }
            PluginLog.CadRunning();
            Dictionary<string, bool> seenC =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool> seenT =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool> seenL =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            using (Transaction tr =
                document.Database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    tr, document.Database, cleanLayer, excluded);
                for (int i = 0; i < ids.Length; i++)
                {
                    Entity entity = tr.GetObject(ids[i], OpenMode.ForRead) as Entity;
                    if (entity == null || layerFilter.IsEntityBlocked(entity))
                    {
                        continue;
                    }
                    string handle = SafeHandle(entity);
                    if (handle.Length == 0)
                    {
                        continue;
                    }
                    string layer = (entity.Layer ?? "").Trim();
                    if (entity is Circle)
                    {
                        if (!seenC.ContainsKey(handle))
                        {
                            seenC[handle] = true;
                            pick.ContourHandles.Add(handle);
                            AddUniqueString(pick.ScanLayers, seenL, layer);
                        }
                    }
                    else if (entity is Polyline)
                    {
                        Polyline pl = (Polyline)entity;
                        if (IsClosedPolylineEntity(pl))
                        {
                            if (!seenC.ContainsKey(handle))
                            {
                                seenC[handle] = true;
                                pick.ContourHandles.Add(handle);
                                AddUniqueString(pick.ScanLayers, seenL, layer);
                            }
                        }
                        else
                        {
                            pick.IgnoredReasons.Add(
                                "LWPOLYLINE " + handle + ": unclosed contour");
                        }
                    }
                    else if (entity is Polyline2d)
                    {
                        pick.IgnoredReasons.Add(
                            "POLYLINE " + handle +
                            ": legacy heavy polyline (convert to LWPOLYLINE)");
                    }
                    else if (entity is DBText || entity is MText ||
                             entity is AttributeReference || entity is BlockReference)
                    {
                        if (!seenT.ContainsKey(handle))
                        {
                            seenT[handle] = true;
                            pick.TextHandles.Add(handle);
                            AddUniqueString(pick.ScanLayers, seenL, layer);
                        }
                    }
                    else
                    {
                        pick.IgnoredReasons.Add(
                            entity.GetType().Name + " " + handle +
                            ": not a closed contour");
                    }
                }
                tr.Commit();
            }

            pick.Success = true;
            return pick;
        }

        // V2 Source: src/layout_cad.py:114-135 (lc:closed-poly)
        private static bool IsClosedPolylineEntity(Polyline pl)
        {
            if (pl == null)
            {
                return false;
            }
            if (pl.Closed)
            {
                return true;
            }
            try
            {
                if (pl.NumberOfVertices < 3)
                {
                    return false;
                }
                double length = pl.GetDistanceAtParameter(pl.EndParam) -
                    pl.GetDistanceAtParameter(pl.StartParam);
                if (length <= 1.0)
                {
                    return false;
                }
                return pl.StartPoint.DistanceTo(pl.EndPoint) <= 0.1;
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Task05Layout: closed-poly check failed: " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/layout_cad.py:86-88 (lisp_ssget_exclude_layer_filter)
        private static SelectionFilter BuildSelectionExcludeFilter(
            List<string> excludedLayers)
        {
            if (excludedLayers == null || excludedLayers.Count == 0)
            {
                return null;
            }
            List<string> cleaned = new List<string>();
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < excludedLayers.Count; i++)
            {
                AddUniqueString(cleaned, seen, excludedLayers[i]);
            }
            if (cleaned.Count == 0)
            {
                return null;
            }
            TypedValue[] values = new TypedValue[]
            {
                new TypedValue((int)DxfCode.Operator, "<NOT"),
                new TypedValue(
                    (int)DxfCode.LayerName,
                    string.Join(",", cleaned.ToArray())),
                new TypedValue((int)DxfCode.Operator, "NOT>")
            };
            return new SelectionFilter(values);
        }

        // V2 Source: src/autocut_layout_align_common.py:141-162 (selection_exclude_layers)
        private static List<string> BuildSelectionExcludeLayers(
            string cleanLayer,
            string layoutLayer,
            string frameLayer,
            List<string> extraExcluded)
        {
            List<string> list = new List<string>();
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            AddUniqueString(list, seen, cleanLayer);
            AddUniqueString(list, seen, LAYOUT_PREP_LAYER);
            AddUniqueString(list, seen, OptionsAndPieces.LAYOUT_LAYER);
            AddUniqueString(list, seen, OptionsAndPieces.LEGACY_LAYOUT_LAYER);
            AddUniqueString(list, seen, layoutLayer);
            AddUniqueString(list, seen, OptionsAndPieces.FRAME_LAYER);
            AddUniqueString(list, seen, frameLayer);
            if (extraExcluded != null)
            {
                for (int i = 0; i < extraExcluded.Count; i++)
                {
                    AddUniqueString(list, seen, extraExcluded[i]);
                }
            }
            return list;
        }

        // V2 Source: src/autocut_layout_align_steps.py:155-182 (layer exclusion filter)
        private static List<string> CollectAllEligibleContours(
            ScanData scan,
            string cleanLayer,
            string layoutLayer,
            string frameLayer,
            List<string> extraExcluded)
        {
            List<string> handles = new List<string>();
            if (scan == null || scan.Contours == null)
            {
                return handles;
            }
            List<string> excluded = BuildSelectionExcludeLayers(
                cleanLayer, layoutLayer, frameLayer, extraExcluded);
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < scan.Contours.Count; i++)
            {
                ScanContour c = scan.Contours[i];
                if (c == null || !c.Closed)
                {
                    continue;
                }
                string h = NormalizeHandle(c.Handle);
                if (h.Length == 0 || seen.ContainsKey(h))
                {
                    continue;
                }
                string et = (c.EType ?? "").Trim().ToUpperInvariant();
                if (et.IndexOf("CIRCLE", StringComparison.Ordinal) < 0 &&
                    et.IndexOf("LWPOLYLINE", StringComparison.Ordinal) < 0 &&
                    et != "ACDBPOLYLINE")
                {
                    continue;
                }
                if (IsExcludedByFamily(c.Layer, excluded))
                {
                    continue;
                }
                seen[h] = true;
                handles.Add(h);
            }
            return handles;
        }

        // V2 Source: src/autocut_layout_align_steps.py:155-182 (filter selected handles)
        private static List<string> FilterHandleRowsByLayer(
            ScanData scan,
            List<string> rawHandles,
            string cleanLayer,
            string layoutLayer,
            string frameLayer,
            List<string> extraExcluded)
        {
            List<string> kept = new List<string>();
            if (scan == null || scan.Contours == null || rawHandles == null)
            {
                return kept;
            }
            List<string> excluded = BuildSelectionExcludeLayers(
                cleanLayer, layoutLayer, frameLayer, extraExcluded);
            Dictionary<string, ScanContour> byHandle = BuildContourMap(scan.Contours);
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rawHandles.Count; i++)
            {
                string h = NormalizeHandle(rawHandles[i]);
                if (h.Length == 0 || seen.ContainsKey(h))
                {
                    continue;
                }
                ScanContour row;
                if (!byHandle.TryGetValue(h, out row) || row == null || !row.Closed)
                {
                    continue;
                }
                if (IsExcludedByFamily(row.Layer, excluded))
                {
                    continue;
                }
                seen[h] = true;
                kept.Add(h);
            }
            return kept;
        }

        // V2 Source: src/autocut_layout_align_steps.py:390-415 (block attribute expansion)
        private static void AppendBlockAttributeHandles(
            ScanData scan,
            List<string> selectedTextHandles)
        {
            if (scan == null || selectedTextHandles == null ||
                selectedTextHandles.Count == 0 ||
                scan.Blocks == null || scan.Texts == null)
            {
                return;
            }
            Dictionary<string, bool> selSet =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < selectedTextHandles.Count; i++)
            {
                selSet[NormalizeHandle(selectedTextHandles[i])] = true;
            }
            List<BBox> blkBoxes = new List<BBox>();
            for (int i = 0; i < scan.Blocks.Count; i++)
            {
                AlignRow b = scan.Blocks[i];
                if (b != null && selSet.ContainsKey(NormalizeHandle(b.Handle)))
                {
                    BBox? box = LabelsAndProbe.BBoxOf(b);
                    if (box.HasValue)
                    {
                        blkBoxes.Add(box.Value);
                    }
                }
            }
            if (blkBoxes.Count == 0)
            {
                return;
            }
            for (int i = 0; i < scan.Texts.Count; i++)
            {
                ScanText t = scan.Texts[i];
                if (t == null || !t.Insert.HasValue)
                {
                    continue;
                }
                string et = (t.EType ?? "").ToUpperInvariant();
                if (et.IndexOf("ATTRIB", StringComparison.Ordinal) < 0)
                {
                    continue;
                }
                string th = NormalizeHandle(t.Handle);
                if (th.Length == 0 || selSet.ContainsKey(th))
                {
                    continue;
                }
                Point2D pt = t.Insert.Value;
                for (int bi = 0; bi < blkBoxes.Count; bi++)
                {
                    BBox bb = blkBoxes[bi];
                    if (pt.X >= bb.X0 - 5.0 && pt.X <= bb.X1 + 5.0 &&
                        pt.Y >= bb.Y0 - 5.0 && pt.Y <= bb.Y1 + 5.0)
                    {
                        selSet[th] = true;
                        selectedTextHandles.Add(th);
                        break;
                    }
                }
            }
        }

        // V2 Source: src/core/layout/options_and_pieces.py:170-286
        private static Dictionary<string, object> BuildPlanOptionsDictionary(
            PbRunOptions opts,
            string cleanLayer,
            string alignLayer,
            string layoutLayer,
            string frameLayer)
        {
            Dictionary<string, object> map = new Dictionary<string, object>();
            if (opts.ExtraOptions != null)
            {
                foreach (KeyValuePair<string, object> kv in opts.ExtraOptions)
                {
                    map[kv.Key] = kv.Value;
                }
            }
            map["clean_layer"] = cleanLayer;
            map["align_layer"] = alignLayer;
            map["layout_layer"] = layoutLayer;
            map["frame_layer"] = frameLayer;
            map["pack_mode"] = opts.PackMode ?? OptionsAndPieces.DEFAULT_PACK_MODE;
            map["board_w"] = opts.BoardW;
            map["board_h"] = opts.BoardH;
            map["left_margin"] = opts.LeftMargin;
            map["right_margin"] = opts.RightMargin;
            map["top_margin"] = opts.TopMargin;
            map["bottom_margin"] = opts.BottomMargin;
            map["piece_gap"] = opts.PieceGap;
            map["label_gap"] = opts.LabelGap;
            map["label_col_gap"] = opts.LabelColGap;
            map["label_row_gap"] = opts.LabelRowGap;
            map["board_gap"] = opts.BoardGap;
            map["board_offset_x"] = opts.BoardOffsetX;
            map["customer"] = opts.Customer ?? "";
            map["material"] = opts.Material ?? "";
            map["quantity"] = opts.Quantity ?? "";
            map["layout_pian_features"] = opts.LayoutPianFeatures != null
                ? new List<string>(opts.LayoutPianFeatures)
                : new List<string>();
            map["restrict_to_source_layers"] = opts.RestrictToSourceLayers;
            map["auto_label_fallback"] = opts.AutoLabelFallback;
            map["force_synthetic_labels"] = opts.ForceSyntheticLabels;
            return map;
        }

        // V2 Source: src/cad_runtime.py:373-405 (layer isolation guard)
        private static string ValidateLayerIsolation(
            string layoutLayer,
            string frameLayer,
            string cleanLayer)
        {
            if (Defaults.IsSameLayer(layoutLayer, cleanLayer))
            {
                return "Layout output layer must differ from isolation layer.";
            }
            if (Defaults.IsSameLayer(frameLayer, cleanLayer))
            {
                return "Frame output layer must differ from isolation layer.";
            }
            return "";
        }

        // V2 Source: src/autocut_layout_align_common.py:39-61 (_matches_layer_family)
        private static bool IsExcludedByFamily(string layerName, List<string> excludedBases)
        {
            string norm = (layerName ?? "").Trim();
            if (norm.Length == 0 || excludedBases == null)
            {
                return false;
            }
            for (int i = 0; i < excludedBases.Count; i++)
            {
                string b = (excludedBases[i] ?? "").Trim();
                if (b.Length == 0)
                {
                    continue;
                }
                if (string.Equals(norm, b, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                if (norm.Length > b.Length &&
                    norm.StartsWith(b, StringComparison.OrdinalIgnoreCase))
                {
                    bool allDigits = true;
                    for (int k = b.Length; k < norm.Length; k++)
                    {
                        if (!char.IsDigit(norm[k]))
                        {
                            allDigits = false;
                            break;
                        }
                    }
                    if (allDigits)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        // V2 Source: src/autocut_layout_align_steps.py:445-465 (extract rejections)
        private static List<LayoutRejection> ExtractRejections(LayoutResult layout)
        {
            List<LayoutRejection> list = new List<LayoutRejection>();
            if (layout == null || layout.Collected == null ||
                layout.Collected.Rejected == null)
            {
                return list;
            }
            for (int i = 0; i < layout.Collected.Rejected.Count; i++)
            {
                LayoutRejection rej = layout.Collected.Rejected[i] as LayoutRejection;
                if (rej != null)
                {
                    list.Add(rej);
                }
            }
            return list;
        }

        // V2 Source: src/autocut_layout_align_common.py:570-594 (_oversized_prompt_needed)
        private static bool HasOversizedOnlyRejects(
            LayoutResult layout,
            List<LayoutRejection> rejected)
        {
            if (layout == null || rejected == null || rejected.Count == 0)
            {
                return false;
            }
            for (int i = 0; i < rejected.Count; i++)
            {
                if (!rejected[i].Oversized)
                {
                    return false;
                }
            }
            if (layout.Collected == null ||
                (layout.Collected.MissingHandles != null &&
                 layout.Collected.MissingHandles.Count > 0) ||
                layout.Collected.Pieces == null ||
                layout.Collected.Pieces.Count == 0)
            {
                return false;
            }
            int problemCount = layout.Problems == null ? 0 : layout.Problems.Count;
            int skippedCount = layout.SkippedExceptions == null
                ? 0 : layout.SkippedExceptions.Count;
            return problemCount == rejected.Count ||
                (problemCount == 0 && skippedCount == rejected.Count);
        }

        // V2 Source: src/autocut_layout_align_steps.py:619-665 (missing handle check)
        private static List<string> FindMissingPlannedHandles(
            List<string> inputHandles,
            LayoutResult layout,
            List<LayoutRejection> isolatedOversized)
        {
            Dictionary<string, bool> covered =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (layout != null && layout.Items != null)
            {
                for (int i = 0; i < layout.Items.Count; i++)
                {
                    BoardItem it = layout.Items[i];
                    if (it != null && it.Members != null)
                    {
                        for (int m = 0; m < it.Members.Count; m++)
                        {
                            covered[NormalizeHandle(it.Members[m].Handle)] = true;
                        }
                    }
                }
            }
            if (isolatedOversized != null)
            {
                for (int i = 0; i < isolatedOversized.Count; i++)
                {
                    LayoutRejection rej = isolatedOversized[i];
                    if (rej != null && rej.Members != null)
                    {
                        for (int m = 0; m < rej.Members.Count; m++)
                        {
                            covered[NormalizeHandle(rej.Members[m].Handle)] = true;
                        }
                    }
                }
            }
            if (layout != null && layout.EmbeddedFilteredHandles != null)
            {
                for (int i = 0; i < layout.EmbeddedFilteredHandles.Count; i++)
                {
                    covered[NormalizeHandle(layout.EmbeddedFilteredHandles[i])] = true;
                }
            }
            List<string> missing = new List<string>();
            for (int i = 0; i < inputHandles.Count; i++)
            {
                string h = NormalizeHandle(inputHandles[i]);
                if (h.Length > 0 && !covered.ContainsKey(h))
                {
                    missing.Add(h);
                }
            }
            return missing;
        }

        // V2 Source: src/autocut_layout_align_steps.py:668-672 (check-only result)
        private static void PopulateCheckOnlyResult(
            PbApplyResult result,
            LayoutResult layout,
            List<LayoutRejection> isolatedOversized)
        {
            result.Success = true;
            result.Applied = false;
            result.Completed = true;
            result.BoardCount = layout.Boards == null ? 0 : layout.Boards.Count;
            result.ItemCount = layout.Items == null ? 0 : layout.Items.Count;
            result.SkippedCount = layout.SkippedExceptions == null
                ? 0 : layout.SkippedExceptions.Count;
            if (layout.SkippedExceptions != null)
            {
                result.SkippedExceptions.AddRange(layout.SkippedExceptions);
            }
            if (layout.Boards != null)
            {
                for (int i = 0; i < layout.Boards.Count; i++)
                {
                    BoardState b = layout.Boards[i];
                    PbApplyBoardResult br = new PbApplyBoardResult();
                    br.Index = b.Index;
                    br.Left = b.Box.X0;
                    br.Bottom = b.Box.Y0;
                    br.Right = b.Box.X1;
                    br.Top = b.Box.Y1;
                    br.InnerLeft = b.InnerBox.X0;
                    br.InnerBottom = b.InnerBox.Y0;
                    br.InnerRight = b.InnerBox.X1;
                    br.InnerTop = b.InnerBox.Y1;
                    br.RepeatCount = LayoutPart2.GetRepeatCount(b);
                    br.Fill = b.Fill.HasValue ? b.Fill.Value : 0.0;
                    result.Boards.Add(br);
                }
            }
            if (layout.Items != null)
            {
                for (int i = 0; i < layout.Items.Count; i++)
                {
                    BoardItem it = layout.Items[i];
                    PbApplyItemResult ir = new PbApplyItemResult();
                    ir.Order = it.Order.HasValue ? it.Order.Value : (i + 1);
                    ir.Plate = it.Plate.HasValue ? it.Plate.Value : 0;
                    ir.Label = it.Label ?? "";
                    ir.Left = it.ShapeTarget.X0;
                    ir.Bottom = it.ShapeTarget.Y0;
                    ir.Right = it.ShapeTarget.X1;
                    ir.Top = it.ShapeTarget.Y1;
                    if (it.LabelTarget.HasValue)
                    {
                        ir.LabelX = it.LabelTarget.Value.X;
                        ir.LabelY = it.LabelTarget.Value.Y;
                    }
                    ir.RotationAngleDeg = it.RotationAngleDeg;
                    ir.ShapeDx = it.ShapeDx;
                    ir.ShapeDy = it.ShapeDy;
                    if (it.Members != null)
                    {
                        for (int m = 0; m < it.Members.Count; m++)
                        {
                            ir.SourceHandles.Add(NormalizeHandle(it.Members[m].Handle));
                        }
                    }
                    result.Items.Add(ir);
                }
            }
            PopulateOversizedSummaryOnly(result, isolatedOversized, isolatedOversized);
            result.Message = string.Format(
                CultureInfo.InvariantCulture,
                "PB check completed: {0} board(s), {1} item(s), {2} skipped.",
                result.BoardCount, result.ItemCount, result.SkippedCount);
        }

        // V2 Source: src/autocut_layout_align_common.py:203-267
    }
}
