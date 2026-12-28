using System;
using System.Collections.Generic;

namespace PureCS.Core.Impurity
{
    /// <summary>
    /// 1:1 port of src/impurity_cleanup_core_classify.py (lines 701-1152):
    /// CleanupClassifyOpenAndSummarize, BuildCleanupPlan, VerifyCleanupInvariants.
    /// </summary>
    public static partial class ImpurityClassify
    {
        private static bool StrictlyInsideHole(ImpurityBox bbox, ImpurityEntity holeEnt, double pad)
        {
            if (holeEnt == null || !holeEnt.HasBbox)
            {
                return false;
            }
            ImpurityBox hb = holeEnt.Bbox;
            if (!(bbox.MinX > hb.MinX + pad && bbox.MaxX < hb.MaxX - pad
                && bbox.MinY > hb.MinY + pad && bbox.MaxY < hb.MaxY - pad))
            {
                return false;
            }
            double cx = (bbox.MinX + bbox.MaxX) * 0.5;
            double cy = (bbox.MinY + bbox.MaxY) * 0.5;
            if (!ImpurityGeometry.PointInClosedEntity(cx, cy, holeEnt))
            {
                return false;
            }
            if (!ImpurityGeometry.PointInClosedEntity(bbox.MinX, bbox.MinY, holeEnt)) return false;
            if (!ImpurityGeometry.PointInClosedEntity(bbox.MaxX, bbox.MinY, holeEnt)) return false;
            if (!ImpurityGeometry.PointInClosedEntity(bbox.MaxX, bbox.MaxY, holeEnt)) return false;
            if (!ImpurityGeometry.PointInClosedEntity(bbox.MinX, bbox.MaxY, holeEnt)) return false;
            return true;
        }

        private static bool OverlapsAnyKeptContour(
            ImpurityBox bbox,
            double pad,
            ImpurityBboxGrid outerKeptGrid,
            List<ImpurityEntity> outerKeptEnts,
            Dictionary<string, List<ImpurityEntity>> keptHolesOf,
            ImpurityBboxGrid loopChainedGrid,
            List<ImpurityBox> loopChainedBboxes)
        {
            List<int> oHits = ImpurityGeometry.QueryBboxGrid(outerKeptGrid, bbox, pad, 256);
            for (int i = 0; i < oHits.Count; i++)
            {
                ImpurityEntity ke = outerKeptEnts[oHits[i]];
                if (!ImpurityGeometry.BboxesOverlap(bbox, ke.Bbox, pad))
                {
                    continue;
                }
                List<ImpurityEntity> holes;
                if (keptHolesOf.TryGetValue(ke.Handle, out holes))
                {
                    bool inEmptyHole = false;
                    for (int hi = 0; hi < holes.Count; hi++)
                    {
                        if (StrictlyInsideHole(bbox, holes[hi], pad))
                        {
                            inEmptyHole = true;
                            break;
                        }
                    }
                    if (inEmptyHole)
                    {
                        continue;
                    }
                }
                return true;
            }
            List<int> lHits = ImpurityGeometry.QueryBboxGrid(loopChainedGrid, bbox, pad, 256);
            for (int i = 0; i < lHits.Count; i++)
            {
                if (ImpurityGeometry.BboxesOverlap(bbox, loopChainedBboxes[lHits[i]], pad))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool OpenTouchesAnyKeptBoundary(
            ImpurityEntity openEnt,
            double tol,
            ImpurityBboxGrid allKeptClosedGrid,
            List<ImpurityEntity> keptClosedEnts,
            ImpurityBboxGrid loopChainedGrid,
            List<ImpurityBox> loopChainedBboxes)
        {
            if (openEnt == null || !openEnt.HasBbox)
            {
                return false;
            }
            ImpurityBox ob = openEnt.Bbox;
            List<int> kHits = ImpurityGeometry.QueryBboxGrid(allKeptClosedGrid, ob, tol, 256);
            for (int i = 0; i < kHits.Count; i++)
            {
                if (ImpurityGeometry.OpenTouchesContourBoundary(openEnt, keptClosedEnts[kHits[i]], tol))
                {
                    return true;
                }
            }
            List<int> lHits = ImpurityGeometry.QueryBboxGrid(loopChainedGrid, ob, tol, 256);
            for (int i = 0; i < lHits.Count; i++)
            {
                if (ImpurityGeometry.BboxesOverlap(ob, loopChainedBboxes[lHits[i]], tol))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool ExplicitClutterContains(
            List<ImpurityTypeStyle> list,
            string etype,
            ImpurityStyle style)
        {
            ImpurityTypeStyle target = new ImpurityTypeStyle(etype, style);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Equals(target))
                {
                    return true;
                }
            }
            return false;
        }

        private static List<ImpurityStyle> SortedStyles(Dictionary<ImpurityStyle, bool> styles)
        {
            List<ImpurityStyle> list = new List<ImpurityStyle>(styles.Keys);
            list.Sort();
            return list;
        }

        // V2 Source: src/impurity_cleanup_core_classify.py:701-1047 (_cleanup_classify_open_and_summarize)
        internal static void CleanupClassifyOpenAndSummarize(ImpurityClassifyContext ctx)
        {
            Dictionary<string, string> isolateReasons = ctx.IsolateReasons;
            List<ImpurityEntity> keptClosedEnts = ctx.KeptClosedEnts;
            List<ImpurityBox> keptClosedBboxes = ctx.KeptClosedBboxes;
            Dictionary<string, List<ImpurityEntity>> keptHolesOf = ctx.KeptHolesOf;
            Dictionary<string, int> effDepth = ctx.EffDepth;
            Dictionary<ImpurityGridKey, List<ImpurityMicroEntry>> microGrid = ctx.MicroGrid;
            double glyphCap = ctx.GlyphCap;
            List<ImpurityEntity> normList = ctx.NormList;
            Dictionary<string, bool> pickedSet = ctx.PickedSet;
            Dictionary<ImpurityStyle, bool> openStyles = ctx.OpenStyles;
            Dictionary<ImpurityStyle, bool> closedStyles = ctx.ClosedStyles;
            Dictionary<ImpurityStyle, bool> textStyles = ctx.TextStyles;
            Dictionary<ImpurityStyle, bool> insertStyles = ctx.InsertStyles;
            Dictionary<string, bool> insertBlocks = ctx.InsertBlocks;
            List<ImpurityTypeStyle> explicitClutterTypes = ctx.ExplicitClutterTypes;
            Dictionary<ImpurityStyle, bool> pickedStyles = ctx.PickedStyles;
            List<double> pickedOpenLens = ctx.PickedOpenLens;
            List<ImpurityEntity> pickedOpenEnts = ctx.PickedOpenEnts;
            List<ImpurityPickedText> pickedTexts = ctx.PickedTexts;
            List<double> pickedTextHeights = ctx.PickedTextHeights;
            double refContourDim = ctx.RefContourDim;
            double minLoopDim = ctx.MinLoopDim;

            List<ImpurityEntity> allStyleOpen = new List<ImpurityEntity>();
            for (int i = 0; i < normList.Count; i++)
            {
                ImpurityEntity e = normList[i];
                if (e.Family == "OPEN"
                    && (ImpurityGeometry.StyleIn(e.Style, openStyles)
                        || ImpurityGeometry.StyleIn(e.Style, closedStyles)))
                {
                    allStyleOpen.Add(e);
                }
            }
            ImpurityLoopInfo loopInfo = ImpurityGeometry.FindLoopChainedOpenInfo(
                allStyleOpen, minLoopDim, 8.0, 25000.0);
            Dictionary<string, bool> loopChainedHandles = loopInfo.KeptHandles;
            List<ImpurityBox> loopChainedBboxes = loopInfo.LoopBboxes;

            List<ImpurityBox> allKeptBboxes = new List<ImpurityBox>(keptClosedBboxes.Count + loopChainedBboxes.Count);
            for (int i = 0; i < keptClosedBboxes.Count; i++) allKeptBboxes.Add(keptClosedBboxes[i]);
            for (int i = 0; i < loopChainedBboxes.Count; i++) allKeptBboxes.Add(loopChainedBboxes[i]);

            double minKeptContourWidth = refContourDim;
            double maxKeptDim = 0.0;
            if (allKeptBboxes.Count > 0)
            {
                minKeptContourWidth = Math.Min(
                    allKeptBboxes[0].MaxX - allKeptBboxes[0].MinX,
                    allKeptBboxes[0].MaxY - allKeptBboxes[0].MinY);
                maxKeptDim = Math.Max(
                    allKeptBboxes[0].MaxX - allKeptBboxes[0].MinX,
                    allKeptBboxes[0].MaxY - allKeptBboxes[0].MinY);
                for (int i = 1; i < allKeptBboxes.Count; i++)
                {
                    double bw = allKeptBboxes[i].MaxX - allKeptBboxes[i].MinX;
                    double bh = allKeptBboxes[i].MaxY - allKeptBboxes[i].MinY;
                    double bMin = Math.Min(bw, bh);
                    double bMax = Math.Max(bw, bh);
                    if (bMin < minKeptContourWidth) minKeptContourWidth = bMin;
                    if (bMax > maxKeptDim) maxKeptDim = bMax;
                }
            }

            List<ImpurityEntity> outerKeptEnts = new List<ImpurityEntity>();
            List<ImpurityBox> outerKeptBoxes = new List<ImpurityBox>();
            for (int i = 0; i < keptClosedEnts.Count; i++)
            {
                ImpurityEntity ke = keptClosedEnts[i];
                int ked = 0;
                effDepth.TryGetValue(ke.Handle, out ked);
                if ((ked % 2) == 0)
                {
                    outerKeptEnts.Add(ke);
                    outerKeptBoxes.Add(ke.Bbox);
                }
            }
            ImpurityBboxGrid outerKeptGrid = ImpurityGeometry.BuildBboxGrid(outerKeptBoxes, null, 0.0, 64);
            ImpurityBboxGrid allKeptClosedGrid = ImpurityGeometry.BuildBboxGrid(keptClosedBboxes, null, 0.0, 64);
            ImpurityBboxGrid loopChainedGrid = ImpurityGeometry.BuildBboxGrid(loopChainedBboxes, null, 0.0, 64);

            bool hasMinPickedOpenLen = pickedOpenLens.Count > 0;
            double minPickedOpenLen = 0.0;
            if (hasMinPickedOpenLen)
            {
                minPickedOpenLen = pickedOpenLens[0];
                for (int i = 1; i < pickedOpenLens.Count; i++)
                {
                    if (pickedOpenLens[i] < minPickedOpenLen) minPickedOpenLen = pickedOpenLens[i];
                }
            }
            double minPickedTextH = 0.0;
            if (pickedTextHeights.Count > 0)
            {
                minPickedTextH = pickedTextHeights[0];
                for (int i = 1; i < pickedTextHeights.Count; i++)
                {
                    if (pickedTextHeights[i] < minPickedTextH) minPickedTextH = pickedTextHeights[i];
                }
            }

            bool enforceOpenBoundary = false;
            if (pickedOpenEnts.Count > 0 && allKeptBboxes.Count > 0)
            {
                enforceOpenBoundary = true;
                for (int i = 0; i < pickedOpenEnts.Count; i++)
                {
                    ImpurityEntity pe = pickedOpenEnts[i];
                    if (!loopChainedHandles.ContainsKey(pe.Handle)
                        && !OpenTouchesAnyKeptBoundary(pe, 6.0, allKeptClosedGrid, keptClosedEnts, loopChainedGrid, loopChainedBboxes))
                    {
                        enforceOpenBoundary = false;
                        break;
                    }
                }
            }

            bool hasAnonPicked = false;
            foreach (string bn in insertBlocks.Keys)
            {
                if (bn.StartsWith("*U", StringComparison.Ordinal))
                {
                    hasAnonPicked = true;
                    break;
                }
            }

            Dictionary<int, bool> keptCurveAcis = new Dictionary<int, bool>();
            foreach (ImpurityStyle st in openStyles.Keys)
            {
                ImpurityStyle cs = ImpurityGeometry.CanonStyle(st);
                if (cs.Eff > 0 && cs.Tc == 0) keptCurveAcis[cs.Eff] = true;
            }
            foreach (ImpurityStyle st in closedStyles.Keys)
            {
                ImpurityStyle cs = ImpurityGeometry.CanonStyle(st);
                if (cs.Eff > 0 && cs.Tc == 0) keptCurveAcis[cs.Eff] = true;
            }

            int maxSampleLen = 8;
            bool allSamplesCompact = true;
            if (pickedTexts.Count > 0)
            {
                maxSampleLen = 0;
                for (int i = 0; i < pickedTexts.Count; i++)
                {
                    string ct = pickedTexts[i].CleanText;
                    if (ct.Length > maxSampleLen) maxSampleLen = ct.Length;
                    if (ct.Length > 0 && !(ImpurityConsts.COMPACT_CODE_RE.IsMatch(ct) && ct.Length <= 12))
                    {
                        allSamplesCompact = false;
                    }
                }
            }

            for (int i = 0; i < normList.Count; i++)
            {
                ImpurityEntity e = normList[i];
                string h = e.Handle;
                if (pickedSet.ContainsKey(h) || isolateReasons.ContainsKey(h))
                {
                    continue;
                }
                string fam = e.Family;
                if (fam == "CLOSED")
                {
                    if (!ImpurityGeometry.StyleIn(e.Style, pickedStyles)
                        || !ImpurityGeometry.StyleIn(e.Style, closedStyles))
                    {
                        isolateReasons[h] = "unselected_color";
                    }
                    continue;
                }
                if (fam == "DIMENSION")
                {
                    continue;
                }
                if (fam == "CLUTTER_TYPE")
                {
                    if (!ImpurityGeometry.StyleIn(e.Style, pickedStyles)
                        || !ExplicitClutterContains(explicitClutterTypes, e.Etype, e.Style))
                    {
                        isolateReasons[h] = "annotation_or_hatch_type";
                    }
                    continue;
                }
                if (fam == "INSERT")
                {
                    string bnameUp = (e.BlockName ?? "").ToUpperInvariant();
                    bool isAnonBlk = bnameUp.StartsWith("*U", StringComparison.Ordinal);
                    bool explicitMatch = (insertStyles.Count > 0 && ImpurityGeometry.StyleIn(e.Style, insertStyles))
                        && (insertBlocks.Count == 0
                            || insertBlocks.ContainsKey(bnameUp)
                            || (hasAnonPicked && isAnonBlk));
                    if (explicitMatch)
                    {
                        continue;
                    }
                    if (e.AttrTexts.Count > 0)
                    {
                        bool hasCompactAttr = false;
                        for (int ai = 0; ai < e.AttrTexts.Count; ai++)
                        {
                            if (ImpurityText.IsCompactLabelText(e.AttrTexts[ai]))
                            {
                                hasCompactAttr = true;
                                break;
                            }
                        }
                        if (hasCompactAttr)
                        {
                            double maxAttrBlk = Math.Max(800.0, refContourDim * 1.5);
                            if (e.MaxDim <= 0.0 || e.MaxDim <= maxAttrBlk)
                            {
                                continue;
                            }
                        }
                    }
                    if (!isAnonBlk || e.SubColorsTruncated)
                    {
                        isolateReasons[h] = "unselected_block";
                        continue;
                    }
                    List<int> subCols = new List<int>();
                    for (int si = 0; si < e.SubColors.Count; si++)
                    {
                        if (e.SubColors[si] > 0) subCols.Add(e.SubColors[si]);
                    }
                    if (subCols.Count == 0)
                    {
                        isolateReasons[h] = "unselected_block";
                        continue;
                    }
                    bool allInKept = true;
                    for (int si = 0; si < subCols.Count; si++)
                    {
                        if (!keptCurveAcis.ContainsKey(subCols[si]))
                        {
                            allInKept = false;
                            break;
                        }
                    }
                    if (!allInKept)
                    {
                        isolateReasons[h] = "unselected_color";
                        continue;
                    }
                    if (keptCurveAcis.Count > 0 && e.HasBbox
                        && OverlapsAnyKeptContour(e.Bbox, 5.0, outerKeptGrid, outerKeptEnts, keptHolesOf, loopChainedGrid, loopChainedBboxes)
                        && (maxKeptDim <= 0.0 || e.MaxDim <= maxKeptDim * 2.5))
                    {
                        continue;
                    }
                    isolateReasons[h] = "unselected_block";
                    continue;
                }
                if (fam == "OPEN")
                {
                    if (!ImpurityGeometry.StyleIn(e.Style, pickedStyles))
                    {
                        isolateReasons[h] = "unselected_color";
                        continue;
                    }
                    bool inOpenWl = ImpurityGeometry.StyleIn(e.Style, openStyles);
                    bool inClosedWl = ImpurityGeometry.StyleIn(e.Style, closedStyles);
                    if (!inOpenWl && !inClosedWl)
                    {
                        isolateReasons[h] = "unselected_color";
                        continue;
                    }
                    if (e.Perim < 1.2 && (!hasMinPickedOpenLen || minPickedOpenLen > 5.0))
                    {
                        if (!loopChainedHandles.ContainsKey(h))
                        {
                            isolateReasons[h] = "micro_sliver";
                            continue;
                        }
                    }
                    if (glyphCap >= 3.0 && e.MaxDim <= glyphCap && !loopChainedHandles.ContainsKey(h))
                    {
                        if ((e.Nv >= 8 && (double)e.Nv / Math.Max(e.Perim, 1.0) >= 0.22)
                            || CountMicroNeighbors(microGrid, e, 30.0) >= 5)
                        {
                            isolateReasons[h] = "outlined_glyph";
                            continue;
                        }
                    }
                    if (inOpenWl && hasMinPickedOpenLen && minPickedOpenLen >= 40.0
                        && !loopChainedHandles.ContainsKey(h)
                        && e.Perim < Math.Min(15.0, minPickedOpenLen * 0.25)
                        && CountMicroNeighbors(microGrid, e, 25.0) >= 3)
                    {
                        isolateReasons[h] = "outlined_glyph";
                        continue;
                    }
                    if (ImpurityGeometry.IsAcuteArrowhead(e)
                        && (!e.HasBbox || !OverlapsAnyKeptContour(e.Bbox, 1.0, outerKeptGrid, outerKeptEnts, keptHolesOf, loopChainedGrid, loopChainedBboxes)))
                    {
                        isolateReasons[h] = "open_arrowhead";
                        continue;
                    }
                    if (!inOpenWl)
                    {
                        if (loopChainedHandles.ContainsKey(h))
                        {
                            continue;
                        }
                        double minCutLen = Math.Max(12.0, Math.Min(25.0, minKeptContourWidth * 0.40));
                        if (e.Perim >= minCutLen && e.HasBbox
                            && OverlapsAnyKeptContour(e.Bbox, 4.0, outerKeptGrid, outerKeptEnts, keptHolesOf, loopChainedGrid, loopChainedBboxes))
                        {
                            continue;
                        }
                        isolateReasons[h] = "open_clutter_unselected";
                        continue;
                    }
                    if (enforceOpenBoundary && !loopChainedHandles.ContainsKey(h))
                    {
                        if (!OpenTouchesAnyKeptBoundary(e, 6.0, allKeptClosedGrid, keptClosedEnts, loopChainedGrid, loopChainedBboxes))
                        {
                            isolateReasons[h] = "open_non_cutline";
                            continue;
                        }
                    }
                    continue;
                }
                if (fam == "TEXT")
                {
                    string cleanT = e.CleanText;
                    if (cleanT.Length == 0)
                    {
                        isolateReasons[h] = "empty_text";
                        continue;
                    }
                    double eth = ImpurityText.EffectiveTextHeight(e);
                    if (minPickedTextH >= 25.0 && eth > 0.1 && eth < minPickedTextH * 0.38)
                    {
                        isolateReasons[h] = "micro_accessory_text";
                        continue;
                    }
                    if (ImpurityText.IsDimNumericText(cleanT))
                    {
                        continue;
                    }
                    if (ImpurityText.IsCompactLabelText(cleanT))
                    {
                        continue;
                    }
                    if (textStyles.Count == 0)
                    {
                        isolateReasons[h] = "unselected_text";
                        continue;
                    }
                    if (!ImpurityGeometry.StyleIn(e.Style, textStyles))
                    {
                        isolateReasons[h] = "unselected_color";
                        continue;
                    }
                    if (allSamplesCompact)
                    {
                        if (cleanT.Length > Math.Max(18, maxSampleLen * 3))
                        {
                            isolateReasons[h] = "summary_note_text";
                            continue;
                        }
                        if (cleanT.IndexOf('\n') >= 0 && cleanT.Length > 14)
                        {
                            isolateReasons[h] = "summary_note_text";
                            continue;
                        }
                        if (ImpurityConsts.MULTI_DIM_SPEC_RE.IsMatch(cleanT))
                        {
                            isolateReasons[h] = "summary_note_text";
                            continue;
                        }
                        bool hasSpecTerm = false;
                        for (int ti = 0; ti < ImpurityConsts.NON_LABEL_SPEC_TERMS.Length; ti++)
                        {
                            if (cleanT.IndexOf(ImpurityConsts.NON_LABEL_SPEC_TERMS[ti], StringComparison.Ordinal) >= 0)
                            {
                                hasSpecTerm = true;
                                break;
                            }
                        }
                        if (hasSpecTerm)
                        {
                            isolateReasons[h] = "summary_note_text";
                            continue;
                        }
                    }
                    else
                    {
                        if (cleanT.Length > Math.Max(36, (int)(maxSampleLen * 2.8)))
                        {
                            isolateReasons[h] = "summary_note_text";
                            continue;
                        }
                    }
                }
            }

            ImpurityCleanupPlan plan = new ImpurityCleanupPlan();
            plan.CleanLayer = ctx.CleanLayer;
            plan.CleanOutputLayer = ctx.CleanOutputLayer;
            plan.CleanMode = ctx.CleanMode;
            plan.AlreadyIsolated = ctx.AlreadyIsolated;
            plan.ProtectedPluginCount = ctx.ProtectedPluginHandles.Count;
            plan.IsolateReasons = isolateReasons;

            for (int i = 0; i < normList.Count; i++)
            {
                string h = normList[i].Handle;
                string r;
                if (isolateReasons.TryGetValue(h, out r) && !pickedSet.ContainsKey(h))
                {
                    plan.IsolateHandles.Add(h);
                    int prev;
                    plan.ReasonCounts.TryGetValue(r, out prev);
                    plan.ReasonCounts[r] = prev + 1;
                }
                else
                {
                    plan.KeepHandles.Add(h);
                }
            }

            Dictionary<int, bool> aciSet = new Dictionary<int, bool>();
            foreach (ImpurityStyle st in closedStyles.Keys)
            {
                if (st.Eff > 0) aciSet[st.Eff] = true;
            }
            foreach (ImpurityStyle st in openStyles.Keys)
            {
                if (st.Eff > 0) aciSet[st.Eff] = true;
            }
            List<int> sampleAciList = new List<int>(aciSet.Keys);
            sampleAciList.Sort();
            plan.ProtectedSampleColors = sampleAciList;

            plan.SampleSummary.PickedCount = ctx.PickedEnts.Count;
            plan.SampleSummary.ClosedStyles = SortedStyles(closedStyles);
            plan.SampleSummary.OpenStyles = SortedStyles(openStyles);
            plan.SampleSummary.TextStyles = SortedStyles(textStyles);
            plan.SampleSummary.RefContourDim = Math.Round(refContourDim, 2);
            plan.EmptySelection = false;

            ctx.Result = VerifyCleanupInvariants(normList, plan, pickedSet.Keys);
        }

        // V2 Source: src/impurity_cleanup_core_classify.py:1050-1057 (build_cleanup_plan)
        public static ImpurityCleanupPlan BuildCleanupPlan(
            IList<ImpurityRawEntity> entities,
            ICollection<string> pickedHandles,
            ImpurityCleanupOptions options)
        {
            ImpurityClassifyContext ctx = CleanupPrepare(entities, pickedHandles, options);
            if (ctx.EmptyPlan != null)
            {
                return ctx.EmptyPlan;
            }
            CleanupClassifyClosed(ctx);
            CleanupClassifyOpenAndSummarize(ctx);
            return ctx.Result;
        }

        // V2 Source: src/impurity_cleanup_core_classify.py:1060-1152 (verify_cleanup_invariants)
        public static ImpurityCleanupPlan VerifyCleanupInvariants(
            IList<ImpurityRawEntity> entities,
            ImpurityCleanupPlan plan,
            ICollection<string> pickedHandles)
        {
            List<ImpurityEntity> normList = new List<ImpurityEntity>();
            if (entities != null)
            {
                for (int i = 0; i < entities.Count; i++)
                {
                    ImpurityEntity ent = NormalizeEntity(entities[i]);
                    if (ent != null)
                    {
                        normList.Add(ent);
                    }
                }
            }
            return VerifyCleanupInvariants(normList, plan, pickedHandles);
        }

        // V2 Source: src/impurity_cleanup_core_classify.py:1060-1152 (verify_cleanup_invariants)
        public static ImpurityCleanupPlan VerifyCleanupInvariants(
            IList<ImpurityEntity> entities,
            ImpurityCleanupPlan plan,
            ICollection<string> pickedHandles)
        {
            if (plan == null || plan.IsolateHandles == null || plan.IsolateHandles.Count == 0)
            {
                if (plan != null && plan.AutoRevertedHandles == null)
                {
                    plan.AutoRevertedHandles = new List<string>();
                }
                return plan;
            }

            Dictionary<string, ImpurityEntity> byHandle = new Dictionary<string, ImpurityEntity>(StringComparer.Ordinal);
            if (entities != null)
            {
                for (int i = 0; i < entities.Count; i++)
                {
                    ImpurityEntity ent = entities[i];
                    if (ent != null && !string.IsNullOrEmpty(ent.Handle))
                    {
                        byHandle[ent.Handle] = ent;
                    }
                }
            }

            Dictionary<string, bool> pickedSet = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (pickedHandles != null)
            {
                foreach (string rawH in pickedHandles)
                {
                    string h = ImpurityText.CleanHandle(rawH);
                    if (h.Length > 0)
                    {
                        pickedSet[h] = true;
                    }
                }
            }

            ImpuritySampleSummary summary = plan.SampleSummary ?? new ImpuritySampleSummary();
            Dictionary<ImpurityStyle, bool> closedStyles = new Dictionary<ImpurityStyle, bool>();
            if (summary.ClosedStyles != null)
            {
                for (int i = 0; i < summary.ClosedStyles.Count; i++) closedStyles[summary.ClosedStyles[i]] = true;
            }
            Dictionary<ImpurityStyle, bool> openStyles = new Dictionary<ImpurityStyle, bool>();
            if (summary.OpenStyles != null)
            {
                for (int i = 0; i < summary.OpenStyles.Count; i++) openStyles[summary.OpenStyles[i]] = true;
            }
            Dictionary<int, bool> sampleAci = new Dictionary<int, bool>();
            if (plan.ProtectedSampleColors != null)
            {
                for (int i = 0; i < plan.ProtectedSampleColors.Count; i++)
                {
                    if (plan.ProtectedSampleColors[i] > 0) sampleAci[plan.ProtectedSampleColors[i]] = true;
                }
            }
            foreach (ImpurityStyle st in closedStyles.Keys)
            {
                if (st.Eff > 0) sampleAci[st.Eff] = true;
            }
            foreach (ImpurityStyle st in openStyles.Keys)
            {
                if (st.Eff > 0) sampleAci[st.Eff] = true;
            }

            List<string> keepList = new List<string>(plan.KeepHandles);
            Dictionary<string, bool> keepSet = new Dictionary<string, bool>(StringComparer.Ordinal);
            List<ImpurityBox> keptContourBboxes = new List<ImpurityBox>();
            for (int i = 0; i < keepList.Count; i++)
            {
                string kh = keepList[i];
                keepSet[kh] = true;
                ImpurityEntity kent;
                if (byHandle.TryGetValue(kh, out kent) && kent.Family == "CLOSED" && kent.HasBbox)
                {
                    keptContourBboxes.Add(kent.Bbox);
                }
            }

            ImpurityBboxGrid keptContourGrid = null;
            Dictionary<string, string> isolateReasons = new Dictionary<string, string>(plan.IsolateReasons, StringComparer.Ordinal);
            List<string> reverted = new List<string>();
            List<string> newIsolate = new List<string>();

            for (int i = 0; i < plan.IsolateHandles.Count; i++)
            {
                string h = plan.IsolateHandles[i];
                ImpurityEntity ent;
                byHandle.TryGetValue(h, out ent);
                string reason;
                if (!isolateReasons.TryGetValue(h, out reason))
                {
                    reason = "";
                }
                bool mustKeep = false;
                if (pickedSet.ContainsKey(h))
                {
                    mustKeep = true;
                }
                else if (ent != null)
                {
                    string fam = ent.Family;
                    if (fam == "DIMENSION")
                    {
                        mustKeep = true;
                    }
                    else if (fam == "INSERT" && sampleAci.Count > 0 && !ent.SubColorsTruncated)
                    {
                        List<int> srcCols = (ent.SubColors != null && ent.SubColors.Count > 0)
                            ? ent.SubColors
                            : ent.BlockColors;
                        List<int> blkCols = new List<int>();
                        if (srcCols != null)
                        {
                            for (int ci = 0; ci < srcCols.Count; ci++)
                            {
                                if (srcCols[ci] > 0) blkCols.Add(srcCols[ci]);
                            }
                        }
                        string bnameUp = (ent.BlockName ?? "").ToUpperInvariant();
                        bool isAnon = bnameUp.StartsWith("*U", StringComparison.Ordinal);
                        bool colorOk = isAnon && blkCols.Count > 0;
                        if (colorOk)
                        {
                            for (int ci = 0; ci < blkCols.Count; ci++)
                            {
                                if (!sampleAci.ContainsKey(blkCols[ci]))
                                {
                                    colorOk = false;
                                    break;
                                }
                            }
                        }
                        if (colorOk && ent.HasBbox && keptContourBboxes.Count > 0)
                        {
                            if (keptContourGrid == null)
                            {
                                keptContourGrid = ImpurityGeometry.BuildBboxGrid(keptContourBboxes, null, 0.0, 64);
                            }
                            List<int> kHits = ImpurityGeometry.QueryBboxGrid(keptContourGrid, ent.Bbox, 3.5, 256);
                            for (int ki = 0; ki < kHits.Count; ki++)
                            {
                                if (ImpurityGeometry.BboxesOverlap(ent.Bbox, keptContourBboxes[kHits[ki]], 3.5))
                                {
                                    mustKeep = true;
                                    break;
                                }
                            }
                        }
                    }
                    else if ((fam == "CLOSED" || fam == "OPEN")
                        && !ImpurityConsts.STRUCTURAL_CLUTTER_REASONS.ContainsKey(reason))
                    {
                        if (fam == "CLOSED" && ImpurityGeometry.StyleIn(ent.Style, closedStyles))
                        {
                            mustKeep = true;
                        }
                        else if (fam == "OPEN" && ImpurityGeometry.StyleIn(ent.Style, openStyles))
                        {
                            mustKeep = true;
                        }
                    }
                }

                if (mustKeep)
                {
                    reverted.Add(h);
                    isolateReasons.Remove(h);
                    if (!keepSet.ContainsKey(h))
                    {
                        keepList.Add(h);
                        keepSet[h] = true;
                    }
                }
                else
                {
                    newIsolate.Add(h);
                }
            }

            if (reverted.Count > 0)
            {
                Dictionary<string, int> newCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 0; i < newIsolate.Count; i++)
                {
                    string h = newIsolate[i];
                    string r;
                    if (!isolateReasons.TryGetValue(h, out r))
                    {
                        r = "unknown";
                    }
                    int prev;
                    newCounts.TryGetValue(r, out prev);
                    newCounts[r] = prev + 1;
                }
                plan.KeepHandles = keepList;
                plan.IsolateHandles = newIsolate;
                plan.IsolateReasons = isolateReasons;
                plan.ReasonCounts = newCounts;
                plan.AutoRevertedHandles = reverted;
            }
            else
            {
                plan.AutoRevertedHandles = new List<string>();
            }
            return plan;
        }
    }
}
