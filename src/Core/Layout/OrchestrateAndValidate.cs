using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Contracts;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public sealed class EmbeddedContourFilterResult
    {
        public Dictionary<string, bool> Kept;
        public List<string> Removed;

        // V2 Source: src/core/layout/orchestrate_and_validate.py:45-100 (_filter_embedded_label_contours)
        public EmbeddedContourFilterResult(
            Dictionary<string, bool> kept,
            List<string> removed)
        {
            Kept = kept ?? new Dictionary<string, bool>();
            Removed = removed ?? new List<string>();
        }
    }

    public sealed class LayoutSummary
    {
        public int Pieces;
        public int Boards;
        public int Copies;
        public int Labels;
        public double AverageFill;
        public bool HasLowestFill;
        public int LowestFillPlate;
        public double LowestFillValue;
        public int Rotated;
        public int Arcs;
        public double MaxPieceWidth;
        public double MaxPieceHeight;
    }

    public static partial class OrchestrateAndValidate
    {
        private sealed class SelectedContourEntry
        {
            public string Handle;
            public ScanContour Row;
            public BBox Box;
            public double Area;
            public int EffectiveColor;

            // V2 Source: src/core/layout/orchestrate_and_validate.py:52-63 (_filter_embedded_label_contours)
            public SelectedContourEntry(
                string handle,
                ScanContour row,
                BBox box,
                double area,
                int effectiveColor)
            {
                Handle = handle;
                Row = row;
                Box = box;
                Area = area;
                EffectiveColor = effectiveColor;
            }
        }

        // V2 Source: src/core/layout/orchestrate_and_validate.py:45-100 (_filter_embedded_label_contours)
        public static EmbeddedContourFilterResult _filter_embedded_label_contours(
            IList<ScanContour> contours,
            Dictionary<string, bool> selected,
            Dictionary<string, List<Point2D>> vertices)
        {
            List<SelectedContourEntry> selRows =
                new List<SelectedContourEntry>();
            if (contours != null && selected != null)
            {
                for (int i = 0; i < contours.Count; i++)
                {
                    ScanContour row = contours[i];
                    if (row == null)
                    {
                        continue;
                    }
                    string h = NormalizeHandle(row.Handle);
                    if (selected.ContainsKey(h) && row.Closed)
                    {
                        BBox? box = LabelsAndProbe.BBoxOf(row);
                        double area = row.Area.HasValue ? row.Area.Value : 0.0;
                        if (box.HasValue && area > 0.0)
                        {
                            selRows.Add(new SelectedContourEntry(
                                h,
                                row,
                                box.Value,
                                area,
                                LabelsAndProbe.EffectiveColor(row)));
                        }
                    }
                }
            }
            if (selRows.Count < 2)
            {
                return new EmbeddedContourFilterResult(
                    CopyHandleSet(selected),
                    new List<string>());
            }

            Dictionary<string, SelectedContourEntry> selMeta =
                new Dictionary<string, SelectedContourEntry>();
            List<ScanContour> selDictRows =
                new List<ScanContour>(selRows.Count);
            List<double> spans = new List<double>(selRows.Count);
            for (int i = 0; i < selRows.Count; i++)
            {
                SelectedContourEntry entry = selRows[i];
                selMeta[entry.Handle] = entry;
                selDictRows.Add(entry.Row);
                Size2D sz = OptionsAndPieces._box_size(entry.Box);
                spans.Add(Math.Max(sz.Width, sz.Height));
            }
            spans.Sort();
            double medianSpan = spans.Count > 0 ? spans[spans.Count / 2] : 200.0;
            double cellSize = Math.Max(100.0, Math.Min(2000.0, medianSpan));
            SpatialAndGeometry.BBoxGrid grid = SpatialAndGeometry.BuildBBoxGrid(
                selDictRows, cellSize);

            Dictionary<string, bool> removed = new Dictionary<string, bool>();
            for (int i = 0; i < selRows.Count; i++)
            {
                SelectedContourEntry inner = selRows[i];
                Size2D innerSize = OptionsAndPieces._box_size(inner.Box);
                if (Math.Max(innerSize.Width, innerSize.Height) > 180.0)
                {
                    continue;
                }
                List<ScanContour> cands = SpatialAndGeometry.QueryBBoxGrid(
                    grid.Buckets,
                    grid.Large,
                    selDictRows,
                    inner.Box,
                    cellSize);
                for (int j = 0; j < cands.Count; j++)
                {
                    ScanContour orow = cands[j];
                    string oh = NormalizeHandle(orow.Handle);
                    if (oh == inner.Handle || removed.ContainsKey(oh))
                    {
                        continue;
                    }
                    SelectedContourEntry outer;
                    if (!selMeta.TryGetValue(oh, out outer))
                    {
                        continue;
                    }
                    if (outer.Area <= inner.Area * 12.0)
                    {
                        continue;
                    }
                    if (outer.EffectiveColor == inner.EffectiveColor)
                    {
                        continue;
                    }
                    if (!SpatialAndGeometry.BBoxContains(outer.Box, inner.Box))
                    {
                        continue;
                    }
                    if (SpatialAndGeometry.ShapeContains(
                        orow, inner.Row, vertices))
                    {
                        removed[inner.Handle] = true;
                        break;
                    }
                }
            }
            if (removed.Count == 0)
            {
                return new EmbeddedContourFilterResult(
                    CopyHandleSet(selected),
                    new List<string>());
            }
            Dictionary<string, bool> kept = new Dictionary<string, bool>();
            foreach (string h in selected.Keys)
            {
                if (!removed.ContainsKey(h))
                {
                    kept[h] = true;
                }
            }
            if (kept.Count == 0)
            {
                return new EmbeddedContourFilterResult(
                    CopyHandleSet(selected),
                    new List<string>());
            }
            return new EmbeddedContourFilterResult(
                kept,
                SortedKeys(removed));
        }

        // V2 Source: src/layout_core.py:322-333 (_with_runtime_clean_layer)
        public static Dictionary<string, object> _with_runtime_clean_layer(
            IDictionary<string, object> options)
        {
            Dictionary<string, object> opts = new Dictionary<string, object>();
            if (options != null)
            {
                foreach (KeyValuePair<string, object> kv in options)
                {
                    opts[kv.Key] = kv.Value;
                }
            }
            object cleanValue;
            if (!opts.TryGetValue("clean_layer", out cleanValue) ||
                cleanValue == null)
            {
                string defaultClean = Defaults.NormalizeLayerName(
                    Defaults.CLEAN_DEFAULT_LAYER);
                if (defaultClean.Length > 0)
                {
                    opts["clean_layer"] = defaultClean;
                }
            }
            return opts;
        }

        // V2 Source: src/core/layout/orchestrate_and_validate.py:103-114 (layout_selected)
        // V2 Facade: src/layout_core.py:336-342 (layout_selected)
        public static LayoutResult layout_selected(
            AlignPlan plan,
            ScanData scan,
            IList<string> selectedHandles,
            IDictionary<string, object> options,
            LayoutProgressCallback progressCb)
        {
            try
            {
                return _layout_selected_impl(
                    plan,
                    scan,
                    selectedHandles,
                    _with_runtime_clean_layer(options),
                    progressCb);
            }
            finally
            {
                // Release ephemeral per-run caches so 32-bit processes do not
                // retain hundreds of MB across repeated layout executions.
                ProfileAndFrontier._PIECE_PROFILE_SOURCE_CACHE.Clear();
                ProfileAndFrontier._LABEL_WINDOW_CACHE.Clear();
                Labels.ClearWindowIdentityCache();
            }
        }

        // V2 Source: src/core/layout/orchestrate_and_validate.py:103-114 (layout_selected)
        public static LayoutResult layout_selected(
            AlignPlan plan,
            ScanData scan,
            IList<string> selectedHandles,
            IDictionary<string, object> options)
        {
            return layout_selected(plan, scan, selectedHandles, options, null);
        }

        // V2 Source: src/core/layout/orchestrate_and_validate.py:103-114 (layout_selected)
        public static LayoutResult layout_selected(
            AlignPlan plan,
            ScanData scan,
            IList<string> selectedHandles)
        {
            return layout_selected(
                plan, scan, selectedHandles, (IDictionary<string, object>)null, null);
        }

        // V2 Source: src/core/layout/orchestrate_and_validate.py:103-114 (layout_selected)
        // V2 Facade: src/layout_core.py:336-342 (layout_selected)
        public static LayoutResult layout_selected(
            AlignPlan plan,
            ScanData scan,
            IList<string> selectedHandles,
            LayoutOptions options,
            LayoutProgressCallback progressCb)
        {
            return layout_selected(
                plan,
                scan,
                selectedHandles,
                LayoutOptionsToDictionary(options),
                progressCb);
        }

        // V2 Source: src/core/layout/orchestrate_and_validate.py:117-447 (_layout_selected_impl)
        // V2 Facade: src/layout_core.py:345-348 (_layout_selected_impl)
        public static LayoutResult _layout_selected_impl(
            AlignPlan plan,
            ScanData scan,
            IList<string> selectedHandles,
            IDictionary<string, object> rawOptionsInput,
            LayoutProgressCallback progressCb)
        {
            Dictionary<string, object> rawOpts = new Dictionary<string, object>();
            if (rawOptionsInput != null)
            {
                foreach (KeyValuePair<string, object> kv in rawOptionsInput)
                {
                    rawOpts[kv.Key] = kv.Value;
                }
            }
            LayoutOptions options = OptionsAndPieces.normalize_options(rawOpts);

            Dictionary<string, List<Point2D>> vertices =
                (scan != null && scan.VerticesMap != null)
                ? scan.VerticesMap
                : new Dictionary<string, List<Point2D>>();

            Dictionary<string, bool> selected = new Dictionary<string, bool>();
            if (selectedHandles != null)
            {
                for (int i = 0; i < selectedHandles.Count; i++)
                {
                    string h = NormalizeHandle(selectedHandles[i]);
                    if (h.Length > 0)
                    {
                        selected[h] = true;
                    }
                }
            }
            if (selected.Count == 0)
            {
                throw new ArgumentException("没有选中的闭合多段线或圆");
            }

            List<string> preHealedNotes = new List<string>();
            Dictionary<string, bool> sourceLayers =
                new Dictionary<string, bool>();
            IList<ScanContour> scanContours =
                (scan != null && scan.Contours != null)
                ? scan.Contours
                : (IList<ScanContour>)new ScanContour[0];
            for (int i = 0; i < scanContours.Count; i++)
            {
                ScanContour row = scanContours[i];
                if (row == null)
                {
                    continue;
                }
                string h = NormalizeHandle(row.Handle);
                if (selected.ContainsKey(h))
                {
                    sourceLayers[(row.Layer ?? "").Trim()] = true;
                }
            }

            string layoutLayer = !string.IsNullOrEmpty(options.LayoutLayer)
                ? options.LayoutLayer
                : OptionsAndPieces.LAYOUT_LAYER;
            string frameLayer = !string.IsNullOrEmpty(options.FrameLayer)
                ? options.FrameLayer
                : OptionsAndPieces.FRAME_LAYER;
            string alignLayer = !string.IsNullOrEmpty(options.AlignLayer)
                ? options.AlignLayer
                : LabelsAndProbe.ALIGN_LAYER;

            Dictionary<string, bool> frameLayers =
                new Dictionary<string, bool>();
            frameLayers[OptionsAndPieces.FRAME_LAYER] = true;
            frameLayers[frameLayer] = true;

            Dictionary<string, bool> resultLayers =
                new Dictionary<string, bool>();
            for (int i = 0; i < OptionsAndPieces.RESULT_LAYERS.Length; i++)
            {
                resultLayers[OptionsAndPieces.RESULT_LAYERS[i]] = true;
            }
            resultLayers[layoutLayer] = true;
            resultLayers[alignLayer] = true;

            Dictionary<string, bool> alignCandidates =
                new Dictionary<string, bool>();
            alignCandidates[LabelsAndProbe.ALIGN_LAYER] = true;
            alignCandidates[LabelsAndProbe.ALIGN_PREPROCESS_LAYER] = true;
            alignCandidates[LabelsAndProbe.LEGACY_ALIGN_LAYER] = true;
            alignCandidates[alignLayer] = true;

            Dictionary<string, bool> layoutLayerPair =
                new Dictionary<string, bool>();
            layoutLayerPair[layoutLayer] = true;
            layoutLayerPair[OptionsAndPieces.LAYOUT_LAYER] = true;

            bool restrictSource = options.RestrictToSourceLayers;
            bool selectedFromAlign = false;
            foreach (string ly in sourceLayers.Keys)
            {
                if (IsLayerFamily(ly, alignCandidates))
                {
                    selectedFromAlign = true;
                    break;
                }
            }

            IList<ScanText> scanTexts =
                (scan != null && scan.Texts != null)
                ? scan.Texts
                : (IList<ScanText>)new ScanText[0];
            List<ScanText> texts = new List<ScanText>();
            for (int i = 0; i < scanTexts.Count; i++)
            {
                ScanText row = scanTexts[i];
                if (row == null)
                {
                    continue;
                }
                string layer = (row.Layer ?? "").Trim();
                if (IsLayerFamily(layer, frameLayers))
                {
                    continue;
                }
                if (IsLayerFamily(layer, layoutLayerPair))
                {
                    if (!sourceLayers.ContainsKey(layer))
                    {
                        continue;
                    }
                }
                else if (IsLayerFamily(layer, alignCandidates))
                {
                    if (!(selectedFromAlign && sourceLayers.ContainsKey(layer)))
                    {
                        continue;
                    }
                }
                else if (selectedFromAlign && restrictSource &&
                         sourceLayers.Count > 0)
                {
                    if (!sourceLayers.ContainsKey(layer))
                    {
                        continue;
                    }
                }
                texts.Add(row);
            }

            List<ScanContour> contours = new List<ScanContour>();
            for (int i = 0; i < scanContours.Count; i++)
            {
                ScanContour row = scanContours[i];
                if (row == null)
                {
                    continue;
                }
                string layer = (row.Layer ?? "").Trim();
                if (IsLayerFamily(layer, frameLayers))
                {
                    continue;
                }
                if (restrictSource && sourceLayers.Count > 0)
                {
                    if (!sourceLayers.ContainsKey(layer))
                    {
                        continue;
                    }
                }
                else if (IsLayerFamily(layer, resultLayers))
                {
                    if (!sourceLayers.ContainsKey(layer))
                    {
                        continue;
                    }
                }
                contours.Add(row);
            }

            EmbeddedContourFilterResult embeddedResult =
                _filter_embedded_label_contours(contours, selected, vertices);
            selected = embeddedResult.Kept;
            List<string> embeddedRemoved = embeddedResult.Removed;
            if (embeddedRemoved.Count > 0)
            {
                Dictionary<string, bool> embeddedSet =
                    ToHandleSet(embeddedRemoved);
                List<ScanContour> filteredContours =
                    new List<ScanContour>(contours.Count);
                for (int i = 0; i < contours.Count; i++)
                {
                    string h = NormalizeHandle(contours[i].Handle);
                    if (!embeddedSet.ContainsKey(h))
                    {
                        filteredContours.Add(contours[i]);
                    }
                }
                contours = filteredContours;
                preHealedNotes.Add(
                    "自动过滤 " +
                    embeddedRemoved.Count.ToString(
                        CultureInfo.InvariantCulture) +
                    " 个图形内部镶嵌的异色文字/标记闭环轮廓（保留主轮廓参与排版）");
            }

            AlignPlan filteredPlan;
            if (plan == null)
            {
                AlignOptions buildOptions = new AlignOptions();
                buildOptions.AlignLayer = options.AlignLayer;
                buildOptions.CleanLayer = options.CleanLayer;
                buildOptions.LayoutPianFeatures =
                    options.LayoutPianFeatures != null
                    ? new List<string>(options.LayoutPianFeatures)
                    : new List<string>();
                List<string> matchedAlignLayers = new List<string>();
                foreach (string ly in sourceLayers.Keys)
                {
                    if (IsLayerFamily(ly, alignCandidates))
                    {
                        matchedAlignLayers.Add(ly);
                    }
                }
                matchedAlignLayers.Sort(StringComparer.Ordinal);
                if (matchedAlignLayers.Count > 0)
                {
                    buildOptions.AlignLayer =
                        "__AUTOCUT_KEEP_SELECTED_LAYER__";
                    buildOptions.HorizontalResultLayers = matchedAlignLayers;
                }
                buildOptions.LabelFilter = new KeyValueMap();
                buildOptions.LabelFilter["allow_any_text"] = true;

                List<ScanContour> selContours = new List<ScanContour>();
                List<ScanContour> unselContours = new List<ScanContour>();
                for (int i = 0; i < contours.Count; i++)
                {
                    ScanContour row = contours[i];
                    string h = NormalizeHandle(row.Handle);
                    if (selected.ContainsKey(h))
                    {
                        selContours.Add(row);
                    }
                    else if (row.Closed)
                    {
                        unselContours.Add(row);
                    }
                }

                Dictionary<string, bool> selTextSet =
                    new Dictionary<string, bool>();
                if (options.SelectedTextHandles != null)
                {
                    for (int i = 0; i < options.SelectedTextHandles.Count; i++)
                    {
                        string h = NormalizeHandle(
                            options.SelectedTextHandles[i]);
                        if (h.Length > 0)
                        {
                            selTextSet[h] = true;
                        }
                    }
                }

                List<ScanText> scopedTexts = new List<ScanText>();
                if (selTextSet.Count > 0)
                {
                    for (int i = 0; i < texts.Count; i++)
                    {
                        string h = NormalizeHandle(texts[i].Handle);
                        if (selTextSet.ContainsKey(h))
                        {
                            scopedTexts.Add(texts[i]);
                        }
                    }
                }
                else
                {
                    List<ScanContour> unselRows = new List<ScanContour>();
                    List<double> uSpans = new List<double>();
                    for (int i = 0; i < unselContours.Count; i++)
                    {
                        BBox? ubox = LabelsAndProbe.BBoxOf(unselContours[i]);
                        if (ubox.HasValue)
                        {
                            unselRows.Add(unselContours[i]);
                            Size2D usz = OptionsAndPieces._box_size(ubox.Value);
                            uSpans.Add(Math.Max(usz.Width, usz.Height));
                        }
                    }
                    SpatialAndGeometry.BBoxGrid uGrid = null;
                    double uCell = 200.0;
                    if (unselRows.Count > 0)
                    {
                        uSpans.Sort();
                        uCell = Math.Max(
                            100.0,
                            Math.Min(2000.0, uSpans[uSpans.Count / 2]));
                        uGrid = SpatialAndGeometry.BuildBBoxGrid(
                            unselRows, uCell);
                    }
                    for (int i = 0; i < texts.Count; i++)
                    {
                        ScanText t = texts[i];
                        if (!t.Insert.HasValue)
                        {
                            continue;
                        }
                        Point2D pt = t.Insert.Value;
                        bool ownedByUnsel = false;
                        if (uGrid != null)
                        {
                            BBox qbox = new BBox(
                                pt.X - 1.0e-6,
                                pt.Y - 1.0e-6,
                                pt.X + 1.0e-6,
                                pt.Y + 1.0e-6);
                            List<ScanContour> candUnsel =
                                SpatialAndGeometry.QueryBBoxGrid(
                                    uGrid.Buckets,
                                    uGrid.Large,
                                    unselRows,
                                    qbox,
                                    uCell);
                            for (int j = 0; j < candUnsel.Count; j++)
                            {
                                ScanContour urow = candUnsel[j];
                                BBox? ubox = LabelsAndProbe.BBoxOf(urow);
                                if (ubox.HasValue &&
                                    SpatialAndGeometry.PointInBBox(
                                        pt, ubox, 1.0e-6))
                                {
                                    List<Point2D> upts =
                                        SpatialAndGeometry._member_points(
                                            urow, vertices);
                                    if (upts == null || upts.Count < 3 ||
                                        SpatialAndGeometry.PointInPolygon(
                                            pt, upts))
                                    {
                                        ownedByUnsel = true;
                                        break;
                                    }
                                }
                            }
                        }
                        if (!ownedByUnsel)
                        {
                            scopedTexts.Add(t);
                        }
                    }
                }

                filteredPlan = Grouping.BuildGroups(
                    scopedTexts, selContours, vertices, buildOptions);

                if (selTextSet.Count > 0)
                {
                    Dictionary<string, bool> matchedH =
                        new Dictionary<string, bool>();
                    if (filteredPlan.Groups != null)
                    {
                        for (int gi = 0; gi < filteredPlan.Groups.Count; gi++)
                        {
                            AlignGroup grp = filteredPlan.Groups[gi];
                            if (grp == null || grp.Members == null)
                            {
                                continue;
                            }
                            for (int mi = 0; mi < grp.Members.Count; mi++)
                            {
                                matchedH[NormalizeHandle(
                                    grp.Members[mi].Handle)] = true;
                            }
                        }
                    }
                    List<ScanContour> remContours = new List<ScanContour>();
                    for (int i = 0; i < selContours.Count; i++)
                    {
                        if (!matchedH.ContainsKey(
                            NormalizeHandle(selContours[i].Handle)))
                        {
                            remContours.Add(selContours[i]);
                        }
                    }
                    if (remContours.Count > 0)
                    {
                        Dictionary<string, bool> usedTh =
                            new Dictionary<string, bool>();
                        if (filteredPlan.Groups != null)
                        {
                            for (int gi = 0;
                                gi < filteredPlan.Groups.Count;
                                gi++)
                            {
                                AlignGroup grp = filteredPlan.Groups[gi];
                                string th = (grp != null && grp.Text != null)
                                    ? NormalizeHandle(grp.Text.Handle)
                                    : "";
                                usedTh[th] = true;
                            }
                        }
                        List<ScanText> remTexts = new List<ScanText>();
                        for (int i = 0; i < texts.Count; i++)
                        {
                            if (!usedTh.ContainsKey(
                                NormalizeHandle(texts[i].Handle)))
                            {
                                remTexts.Add(texts[i]);
                            }
                        }
                        AlignPlan extraPlan = Grouping.BuildGroups(
                            remTexts, remContours, vertices, buildOptions);
                        if (extraPlan.Groups != null &&
                            extraPlan.Groups.Count > 0)
                        {
                            List<AlignGroup> merged = new List<AlignGroup>();
                            if (filteredPlan.Groups != null)
                            {
                                merged.AddRange(filteredPlan.Groups);
                            }
                            merged.AddRange(extraPlan.Groups);
                            filteredPlan.Groups = merged;
                        }
                    }
                }
            }
            else
            {
                filteredPlan = plan;
            }

            List<string> selectedList = SortedKeys(selected);
            LayoutCollected collected =
                OptionsAndPieces.collect_selected_pieces(
                    filteredPlan.Groups,
                    selectedList,
                    vertices,
                    options.InnerW,
                    options.InnerH,
                    OptionsAndPieces.DEFAULT_LABEL_HEIGHT,
                    options.LayoutPianFeatures);

            if (plan == null &&
                collected.MissingHandles.Count > 0 &&
                options.AutoLabelFallback)
            {
                Dictionary<string, bool> missingSet =
                    ToHandleSet(collected.MissingHandles);
                List<AlignGroup> synthGroups =
                    PackingStrategy._build_synthetic_groups_for_unlabeled(
                        contours, missingSet.Keys, vertices);
                if (synthGroups != null && synthGroups.Count > 0)
                {
                    LayoutCollected synthCollected =
                        OptionsAndPieces.collect_selected_pieces(
                            synthGroups,
                            SortedKeys(missingSet),
                            vertices,
                            options.InnerW,
                            options.InnerH,
                            OptionsAndPieces.DEFAULT_LABEL_HEIGHT,
                            options.LayoutPianFeatures);
                    collected.Pieces.AddRange(synthCollected.Pieces);
                    collected.Rejected.AddRange(synthCollected.Rejected);
                    Dictionary<string, bool> coveredAll =
                        ToHandleSet(collected.CoveredHandles);
                    for (int i = 0;
                        i < synthCollected.CoveredHandles.Count;
                        i++)
                    {
                        coveredAll[synthCollected.CoveredHandles[i]] = true;
                    }
                    collected.CoveredHandles = SortedKeys(coveredAll);
                    Dictionary<string, bool> remainingMissing =
                        new Dictionary<string, bool>();
                    foreach (string h in selected.Keys)
                    {
                        if (!coveredAll.ContainsKey(h))
                        {
                            remainingMissing[h] = true;
                        }
                    }
                    collected.MissingHandles = SortedKeys(remainingMissing);
                    collected.SyntheticLabelCount = synthCollected.Pieces.Count;
                }
            }

            BBox? drawingBoxOpt = PackingStrategy._selection_box(
                contours, selected.Keys);
            if (!drawingBoxOpt.HasValue)
            {
                List<BBox?> pieceBoxes =
                    new List<BBox?>(collected.Pieces.Count);
                for (int i = 0; i < collected.Pieces.Count; i++)
                {
                    pieceBoxes.Add(collected.Pieces[i].ComponentBox);
                }
                drawingBoxOpt = LabelsAndProbe.RobustAnchorBox(pieceBoxes);
            }
            if (!drawingBoxOpt.HasValue)
            {
                throw new ArgumentException("图纸没有可用于定位的图形");
            }
            BBox drawingBox = drawingBoxOpt.Value;

            List<string> problems = new List<string>();
            List<string> skippedExceptions = new List<string>();
            for (int i = 0; i < collected.MissingHandles.Count; i++)
            {
                skippedExceptions.Add(
                    "选中对象 " + collected.MissingHandles[i] +
                    " 未归入任何编号切件");
            }
            for (int i = 0; i < collected.Rejected.Count; i++)
            {
                LayoutRejection rejected =
                    collected.Rejected[i] as LayoutRejection;
                if (rejected == null)
                {
                    skippedExceptions.Add("未编号：无法排版");
                    continue;
                }
                string detail = string.IsNullOrEmpty(rejected.Reason)
                    ? "无法排版"
                    : rejected.Reason;
                if (rejected.Details != null && rejected.Details.Count > 0)
                {
                    detail += "（" +
                        string.Join("；", rejected.Details.ToArray()) +
                        "）";
                }
                string lbl = string.IsNullOrEmpty(rejected.Label)
                    ? "未编号"
                    : rejected.Label;
                skippedExceptions.Add(lbl + "：" + detail);
            }

            List<LayoutPiece> validPieces = new List<LayoutPiece>();
            for (int i = 0; i < collected.Pieces.Count; i++)
            {
                LayoutPiece piece = collected.Pieces[i];
                List<string> pieceMissing = new List<string>();
                if (piece.Members != null)
                {
                    for (int mi = 0; mi < piece.Members.Count; mi++)
                    {
                        string handle = (piece.Members[mi].Handle ?? "")
                            .ToUpperInvariant();
                        if (handle.Length > 0 && !vertices.ContainsKey(handle))
                        {
                            pieceMissing.Add(handle);
                        }
                    }
                }
                if (pieceMissing.Count > 0)
                {
                    string lbl = string.IsNullOrEmpty(piece.Label)
                        ? "未编号"
                        : piece.Label;
                    int take = Math.Min(4, pieceMissing.Count);
                    string[] firstFour = new string[take];
                    for (int k = 0; k < take; k++)
                    {
                        firstFour[k] = pieceMissing[k];
                    }
                    skippedExceptions.Add(
                        lbl + "：顶点数据缺失（" +
                        string.Join(", ", firstFour) + "）");
                    continue;
                }
                validPieces.Add(piece);
            }

            if (validPieces.Count == 0)
            {
                problems.Add("选中的对象均无法满足板材内区或顶点要求");
                LayoutResult early = new LayoutResult();
                early.Boards = new List<BoardState>();
                early.Items = new List<BoardItem>();
                early.Problems = problems;
                early.SkippedExceptions = skippedExceptions;
                early.AutoHealed = new List<string>();
                early.EmbeddedFilteredHandles =
                    new List<string>(embeddedRemoved);
                early.PieceCount = 0;
                early.BoardCount = 0;
                early.SelectedTotal = collected.SelectedTotal;
                early.DrawingBox = drawingBox;
                early.Collected = collected;
                return early;
            }

            if (options.ForceSyntheticLabels)
            {
                for (int i = 0; i < validPieces.Count; i++)
                {
                    LayoutPiece piece = validPieces[i];
                    AlignGroup grp = CopyAlignGroup(piece.Group);
                    ScanTextPart2 newTxt = new ScanTextPart2();
                    if (grp.Text != null)
                    {
                        newTxt.EType = grp.Text.EType;
                        newTxt.Layer = grp.Text.Layer;
                        newTxt.Color = grp.Text.Color;
                        newTxt.EffectiveColor = grp.Text.EffectiveColor;
                        newTxt.LL = grp.Text.LL;
                        newTxt.UR = grp.Text.UR;
                        newTxt.Insert = grp.Text.Insert;
                        newTxt.RawInsert = grp.Text.RawInsert;
                        newTxt.AlignPoint = grp.Text.AlignPoint;
                        newTxt.DirVec = grp.Text.DirVec;
                        newTxt.Rotation = grp.Text.Rotation;
                        newTxt.Height = grp.Text.Height;
                        newTxt.Width = grp.Text.Width;
                        newTxt.ActualWidth = grp.Text.ActualWidth;
                        newTxt.ActualHeight = grp.Text.ActualHeight;
                        newTxt.Attachment = grp.Text.Attachment;
                        newTxt.RawLL = grp.Text.RawLL;
                        newTxt.RawUR = grp.Text.RawUR;
                    }
                    string lblStr = !string.IsNullOrEmpty(piece.Label)
                        ? piece.Label
                        : (!string.IsNullOrEmpty(grp.Label) ? grp.Label : "");
                    newTxt.Handle = "";
                    newTxt.Synthetic = true;
                    newTxt.Label = lblStr;
                    newTxt.Raw = lblStr;
                    newTxt.Text = lblStr;
                    grp.Text = newTxt;
                    piece.Group = grp;
                }
                preHealedNotes.Add(
                    "已将内嵌/异常原编号自动降级为规范纯文本重建，确保板框下方编号 100% 清晰无重叠");
            }

            double labelTextHeight =
                OptionsAndPieces.uniform_label_text_height(validPieces);
            for (int i = 0; i < validPieces.Count; i++)
            {
                LayoutPiece piece = validPieces[i];
                piece.LabelTextHeight = labelTextHeight;
                if (labelTextHeight > 0.0)
                {
                    LabelMetrics labelMetrics = OptionsAndPieces._label_metrics(
                        piece.Group,
                        OptionsAndPieces.DEFAULT_LABEL_HEIGHT,
                        labelTextHeight);
                    piece.LabelWidth = labelMetrics.Width;
                    piece.LabelHeight = labelMetrics.Height;
                }
            }

            PianExpandResult expanded = OptionsAndPieces._expand_pian_pieces(
                validPieces, options.LayoutPianFeatures);
            validPieces = expanded.Pieces;
            List<string> expandedHandles = expanded.ExpandedHandles;
            bool pianExpanded = expanded.AnyExpanded;
            if (pianExpanded)
            {
                LayoutPart2.SetAllowCopyFastReplicate(options, true);
            }

            PreverifyHealResult healResult =
                GapBandsAndVerify._pack_with_preverify_heal(
                    validPieces,
                    drawingBox,
                    options,
                    vertices,
                    progressCb,
                    true);
            List<BoardState> boards = healResult.Boards;
            List<BoardItem> items = healResult.Items;
            if (pianExpanded)
            {
                BoardMergeResult merged = PackingBoard._merge_identical_boards(
                    boards, options);
                boards = merged.Boards;
                items = merged.Items;
            }
            List<string> autoHealed = new List<string>(preHealedNotes);
            if (healResult.HealedNotes != null)
            {
                autoHealed.AddRange(healResult.HealedNotes);
            }

            LayoutResult layout = new LayoutResult();
            layout.Boards = boards;
            layout.Items = items;
            layout.Problems = new List<string>();
            layout.SkippedExceptions = skippedExceptions;
            layout.AutoHealed = autoHealed;
            layout.EmbeddedFilteredHandles = new List<string>(embeddedRemoved);
            layout.ExpandedHandles = expandedHandles != null
                ? new List<string>(expandedHandles)
                : new List<string>();
            layout.PianExpanded = pianExpanded;
            layout.PieceCount = items.Count;
            layout.BoardCount = boards.Count;
            layout.LabelTextHeight = labelTextHeight;
            layout.SelectedTotal = collected.SelectedTotal;
            layout.DrawingBox = drawingBox;
            layout.Collected = collected;
            layout.Params = options;
            layout.BoardWidth = options.BoardW;
            layout.BoardHeight = options.BoardH;
            layout.LeftMargin = options.LeftMargin;
            layout.RightMargin = options.RightMargin;
            layout.TopMargin = options.TopMargin;
            layout.BottomMargin = options.BottomMargin;
            layout.EdgeMargin = options.EdgeMargin;
            layout.PieceGap = options.PieceGap;
            layout.LabelGap = options.LabelGap;
            layout.LabelColGap = options.LabelColGap;
            layout.LabelRowGap = options.LabelRowGap;
            layout.LayoutLayer = layoutLayer;
            layout.FrameLayer = frameLayer;
            layout.Problems = validate_sheet_layout(
                layout, healResult.PreverifyClean);
            return layout;
        }

    }
}
