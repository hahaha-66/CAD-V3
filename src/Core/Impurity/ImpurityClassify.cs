using System;
using System.Collections.Generic;

namespace PureCS.Core.Impurity
{
    /// <summary>
    /// NormalizeEntity, InduceSampleStyleBenchmarks, CleanupPrepare.
    /// </summary>
    public static partial class ImpurityClassify
    {
        // V2 Source: src/impurity_cleanup_core_classify.py:45-232 (_normalize_entity)
        public static ImpurityEntity NormalizeEntity(ImpurityRawEntity raw)
        {
            if (raw == null)
            {
                return null;
            }
            string h = ImpurityText.CleanHandle(raw.Handle);
            if (h.Length == 0 || raw.InBlock)
            {
                return null;
            }
            string etype = ImpurityGeometry.CanonEtype(raw.Etype);
            string layer = (raw.Layer ?? "0").Trim();
            if (layer.Length == 0)
            {
                layer = "0";
            }

            int eff = 7;
            if (raw.HasEffColor)
            {
                eff = raw.EffColor;
            }
            else if (raw.HasEff)
            {
                eff = raw.EffRawInvalid ? 7 : raw.Eff;
            }
            if (eff <= 0 || eff > 256)
            {
                eff = 7;
            }

            int tc = 0;
            if (raw.HasTrueColor)
            {
                tc = raw.TrueColor;
            }
            else if (raw.HasTc)
            {
                tc = raw.TcRawInvalid ? 0 : raw.Tc;
            }
            if (tc < 0)
            {
                tc = 0;
            }

            List<ImpurityPoint> pts = raw.Pts != null
                ? new List<ImpurityPoint>(raw.Pts)
                : new List<ImpurityPoint>();
            List<double> bulges = (raw.HasBulges && raw.Bulges != null)
                ? new List<double>(raw.Bulges)
                : new List<double>();

            bool hasCenter = raw.HasCenter;
            ImpurityPoint center = raw.Center;
            double radius = raw.Radius;
            if (etype == "CIRCLE" && !hasCenter && pts.Count == 2)
            {
                center = new ImpurityPoint(
                    (pts[0].X + pts[1].X) * 0.5,
                    (pts[0].Y + pts[1].Y) * 0.5);
                hasCenter = true;
                radius = ImpurityGeometry.Hypot(pts[1].X - pts[0].X, pts[1].Y - pts[0].Y) * 0.5;
            }

            bool closedFlag = raw.Closed;
            if (etype == "CIRCLE")
            {
                closedFlag = true;
            }

            bool hasBbox = false;
            ImpurityBox bbox = new ImpurityBox(0.0, 0.0, 0.0, 0.0);
            if (raw.HasBbox)
            {
                bbox = raw.Bbox;
                hasBbox = true;
            }
            else if (etype == "CIRCLE" && hasCenter && radius > 0.0)
            {
                bbox = new ImpurityBox(center.X - radius, center.Y - radius, center.X + radius, center.Y + radius);
                hasBbox = true;
            }
            else if (pts.Count > 0)
            {
                hasBbox = ImpurityGeometry.TryPolyBbox(pts, bulges, closedFlag, out bbox);
            }

            int nv;
            if (raw.HasNv && raw.Nv != 0)
            {
                nv = raw.Nv;
            }
            else if (pts.Count > 0)
            {
                nv = pts.Count;
            }
            else
            {
                nv = etype == "CIRCLE" ? 1 : 0;
            }

            double gap = 0.0;
            bool hasStartPt = false;
            ImpurityPoint startPt = new ImpurityPoint(0.0, 0.0);
            if (raw.HasStartPt)
            {
                startPt = raw.StartPt;
                hasStartPt = true;
            }
            else if (pts.Count > 0)
            {
                startPt = pts[0];
                hasStartPt = true;
            }

            bool hasEndPt = false;
            ImpurityPoint endPt = new ImpurityPoint(0.0, 0.0);
            if (raw.HasEndPt)
            {
                endPt = raw.EndPt;
                hasEndPt = true;
            }
            else if (pts.Count > 0)
            {
                endPt = pts[pts.Count - 1];
                hasEndPt = true;
            }

            if (hasStartPt && hasEndPt && !closedFlag)
            {
                gap = ImpurityGeometry.Hypot(endPt.X - startPt.X, endPt.Y - startPt.Y);
            }

            bool anyBulge6 = false;
            for (int i = 0; i < bulges.Count; i++)
            {
                if (Math.Abs(bulges[i]) > 1e-6)
                {
                    anyBulge6 = true;
                    break;
                }
            }
            bool pseudoClosed = (!closedFlag) && (nv >= 3 || (nv == 2 && anyBulge6)) && (gap <= 0.25);
            bool effClosed = closedFlag || pseudoClosed;

            double area = raw.HasArea ? raw.Area : 0.0;
            double perim = raw.HasPerim ? raw.Perim : 0.0;
            if (etype == "CIRCLE" && radius > 0.0)
            {
                area = Math.PI * radius * radius;
                perim = 2.0 * Math.PI * radius;
            }
            else if (pts.Count > 0 && (!raw.HasArea || !raw.HasPerim))
            {
                double calcA;
                double calcP;
                ImpurityGeometry.PolyAreaAndPerim(pts, bulges, effClosed, out calcA, out calcP);
                if (!raw.HasArea) area = calcA;
                if (!raw.HasPerim) perim = calcP;
            }
            if (etype == "LINE" && perim <= 0.0 && hasStartPt && hasEndPt)
            {
                perim = ImpurityGeometry.Hypot(endPt.X - startPt.X, endPt.Y - startPt.Y);
            }

            if (effClosed && etype != "CIRCLE" && area <= 1e-4)
            {
                if (pts.Count > 0 && pts.Count <= 2 && (bulges.Count == 0 || !anyBulge6))
                {
                    effClosed = false;
                }
                else if (hasBbox && (bbox.MaxX - bbox.MinX) > 1e-3 && (bbox.MaxY - bbox.MinY) > 1e-3)
                {
                    area = 0.5 * (bbox.MaxX - bbox.MinX) * (bbox.MaxY - bbox.MinY);
                }
            }

            string family;
            if (ImpurityConsts.PROTECTED_DIMENSION_TYPES.ContainsKey(etype)
                || etype.IndexOf("DIMENSION", StringComparison.Ordinal) >= 0)
            {
                family = "DIMENSION";
            }
            else if (ImpurityConsts.ALWAYS_CLUTTER_TYPES.ContainsKey(etype))
            {
                family = "CLUTTER_TYPE";
            }
            else if (ImpurityConsts.TEXT_TYPES.ContainsKey(etype))
            {
                family = "TEXT";
            }
            else if (etype == "INSERT")
            {
                family = "INSERT";
            }
            else if (ImpurityConsts.CURVE_TYPES.ContainsKey(etype))
            {
                family = effClosed ? "CLOSED" : "OPEN";
            }
            else
            {
                family = "CLUTTER_TYPE";
            }

            double w = hasBbox ? (bbox.MaxX - bbox.MinX) : 0.0;
            double ht = hasBbox ? (bbox.MaxY - bbox.MinY) : 0.0;
            double maxDim = Math.Max(w, ht);
            double minDim = Math.Min(w, ht);
            if (!hasBbox && area > 0.0)
            {
                double est = Math.Sqrt(area);
                w = est;
                ht = est;
                maxDim = est;
                minDim = est;
            }

            string rawText = raw.Text ?? "";
            string cleanText = family == "TEXT" ? ImpurityText.StripCadText(rawText) : "";
            double textHeight = raw.TextHeight < 0.0 ? 0.0 : raw.TextHeight;
            double rotation = raw.Rotation;
            string blockName = (raw.BlockName ?? "").Trim();

            List<int> subColors = new List<int>();
            bool subColorsTruncated = raw.SubColorsTruncated;
            if (raw.SubColors != null)
            {
                for (int i = 0; i < raw.SubColors.Count; i++)
                {
                    int ci = raw.SubColors[i];
                    if (ci == 998)
                    {
                        subColorsTruncated = true;
                    }
                    else if (ci > 0 && !subColors.Contains(ci))
                    {
                        subColors.Add(ci);
                    }
                }
            }

            // Strict 1:1 with V2 _normalize_entity: only sub_colors is extracted;
            // raw block_colors is not copied during normalization.
            List<int> blockColors = new List<int>();

            List<string> attrTexts = new List<string>();
            if (raw.AttrTexts != null)
            {
                for (int i = 0; i < raw.AttrTexts.Count; i++)
                {
                    string ca = ImpurityText.StripCadText(raw.AttrTexts[i] ?? "");
                    if (ca.Length > 0)
                    {
                        attrTexts.Add(ca);
                    }
                }
            }

            ImpurityEntity ent = new ImpurityEntity();
            ent.Handle = h;
            ent.Etype = etype;
            ent.Family = family;
            ent.Layer = layer;
            ent.Eff = eff;
            ent.Tc = tc;
            ent.Style = new ImpurityStyle(eff, tc);
            ent.Closed = effClosed;
            ent.Pts = pts;
            ent.Bulges = bulges;
            ent.HasCenter = hasCenter;
            ent.Center = center;
            ent.Radius = radius;
            ent.HasBbox = hasBbox;
            ent.Bbox = bbox;
            ent.W = w;
            ent.HDim = ht;
            ent.MaxDim = maxDim;
            ent.MinDim = minDim;
            ent.Nv = nv;
            ent.Area = area;
            ent.Perim = perim;
            ent.HasStartPt = hasStartPt;
            ent.StartPt = startPt;
            ent.HasEndPt = hasEndPt;
            ent.EndPt = endPt;
            ent.Gap = gap;
            ent.RawText = rawText;
            ent.CleanText = cleanText;
            ent.TextHeight = textHeight;
            ent.Rotation = rotation;
            ent.BlockName = blockName;
            ent.SubColors = subColors;
            ent.BlockColors = blockColors;
            ent.SubColorsTruncated = subColorsTruncated;
            ent.AttrTexts = attrTexts;
            return ent;
        }

        // V2 Source: src/impurity_cleanup_core_classify.py:234-309 (_induce_sample_style_benchmarks)
        public static ImpuritySampleBenchmarks InduceSampleStyleBenchmarks(
            IList<ImpurityEntity> pickedEnts,
            IList<ImpurityEntity> normList)
        {
            ImpuritySampleBenchmarks b = new ImpuritySampleBenchmarks();
            Dictionary<ImpurityTypeStyle, bool> explicitSeen = new Dictionary<ImpurityTypeStyle, bool>();

            for (int i = 0; i < pickedEnts.Count; i++)
            {
                ImpurityEntity pe = pickedEnts[i];
                string fam = pe.Family;
                ImpurityStyle st = pe.Style;
                b.PickedStyles[st] = true;
                if (fam == "CLOSED")
                {
                    b.ClosedStyles[st] = true;
                    if (pe.MaxDim > 0.0)
                    {
                        b.PickedContourDims.Add(pe.MaxDim);
                    }
                    if (pe.Etype == "CIRCLE" && pe.MaxDim <= 25.0)
                    {
                        b.PickedSmallCircle = true;
                    }
                    else if (pe.Etype != "CIRCLE" && pe.MaxDim <= 25.0)
                    {
                        b.PickedSmallRect = true;
                    }
                }
                else if (fam == "OPEN")
                {
                    b.OpenStyles[st] = true;
                    b.ClosedStyles[st] = true;
                    b.PickedOpenEnts.Add(pe);
                    if (pe.Perim > 0.0)
                    {
                        b.PickedOpenLens.Add(pe.Perim);
                    }
                }
                else if (fam == "TEXT")
                {
                    b.TextStyles[st] = true;
                    b.PickedTexts.Add(new ImpurityPickedText(pe.RawText, pe.CleanText));
                    double pth = ImpurityText.EffectiveTextHeight(pe);
                    if (pth > 0.1)
                    {
                        b.PickedTextHeights.Add(pth);
                    }
                }
                else if (fam == "INSERT")
                {
                    b.InsertStyles[st] = true;
                    if (pe.BlockName.Length > 0)
                    {
                        b.InsertBlocks[pe.BlockName.ToUpperInvariant()] = true;
                    }
                }
                else
                {
                    ImpurityTypeStyle ts = new ImpurityTypeStyle(pe.Etype, st);
                    if (!explicitSeen.ContainsKey(ts))
                    {
                        explicitSeen[ts] = true;
                        b.ExplicitClutterTypes.Add(ts);
                    }
                }
            }

            if (b.PickedContourDims.Count > 0)
            {
                double minDim = b.PickedContourDims[0];
                for (int i = 1; i < b.PickedContourDims.Count; i++)
                {
                    if (b.PickedContourDims[i] < minDim)
                    {
                        minDim = b.PickedContourDims[i];
                    }
                }
                b.RefContourDim = minDim;
            }
            else
            {
                List<double> candDims = new List<double>();
                for (int i = 0; i < normList.Count; i++)
                {
                    ImpurityEntity e = normList[i];
                    if (e.Family == "CLOSED"
                        && ImpurityGeometry.StyleIn(e.Style, b.ClosedStyles)
                        && e.MaxDim >= 25.0 && e.MaxDim <= 3500.0)
                    {
                        candDims.Add(e.MaxDim);
                    }
                }
                candDims.Sort();
                b.RefContourDim = candDims.Count > 0 ? candDims[candDims.Count / 2] : 120.0;
            }

            b.MinLoopDim = Math.Max(8.0, Math.Min(30.0, b.RefContourDim * 0.25));
            return b;
        }

        // V2 Source: src/impurity_cleanup_core_classify.py:312-419 (_cleanup_prepare)
        internal static ImpurityClassifyContext CleanupPrepare(
            IList<ImpurityRawEntity> entities,
            ICollection<string> pickedHandles,
            ImpurityCleanupOptions options)
        {
            ImpurityCleanupOptions opts = options ?? new ImpurityCleanupOptions();
            string cleanLayer = string.IsNullOrEmpty(opts.CleanLayer)
                ? ImpurityConsts.DEFAULT_CLEAN_LAYER
                : opts.CleanLayer.Trim();
            if (cleanLayer.Length == 0)
            {
                cleanLayer = ImpurityConsts.DEFAULT_CLEAN_LAYER;
            }
            string cleanOutputLayer = string.IsNullOrEmpty(opts.CleanOutputLayer)
                ? ImpurityConsts.DEFAULT_CLEAN_OUTPUT_LAYER
                : opts.CleanOutputLayer.Trim();
            if (cleanOutputLayer.Length == 0)
            {
                cleanOutputLayer = ImpurityConsts.DEFAULT_CLEAN_OUTPUT_LAYER;
            }
            string cleanMode = ImpurityText.NormalizeCleanMode(opts.CleanMode);

            Dictionary<string, bool> protectedLayers = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < ImpurityConsts.DEFAULT_PROTECTED_LAYERS.Length; i++)
            {
                protectedLayers[ImpurityConsts.DEFAULT_PROTECTED_LAYERS[i].ToUpperInvariant()] = true;
            }
            if (opts.ProtectedLayers != null)
            {
                for (int i = 0; i < opts.ProtectedLayers.Count; i++)
                {
                    string txt = (opts.ProtectedLayers[i] ?? "").Trim();
                    if (txt.Length > 0)
                    {
                        protectedLayers[txt.ToUpperInvariant()] = true;
                    }
                }
            }
            string cleanLayerUpper = cleanLayer.ToUpperInvariant();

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

            List<ImpurityEntity> normList = new List<ImpurityEntity>();
            Dictionary<string, ImpurityEntity> byHandle = new Dictionary<string, ImpurityEntity>(StringComparer.Ordinal);
            int alreadyIsolated = 0;
            Dictionary<string, bool> protectedPluginHandles = new Dictionary<string, bool>(StringComparer.Ordinal);

            if (entities != null)
            {
                for (int idx = 0; idx < entities.Count; idx++)
                {
                    if ((idx & 255) == 0 && opts.CancelCheck != null && opts.CancelCheck())
                    {
                        throw new ImpurityCancelledException("\u51c0\u56fe\u5206\u6790\u5df2\u4e2d\u65ad");
                    }
                    ImpurityEntity ent = NormalizeEntity(entities[idx]);
                    if (ent == null)
                    {
                        continue;
                    }
                    string laUp = ent.Layer.ToUpperInvariant();
                    if (string.Equals(laUp, cleanLayerUpper, StringComparison.Ordinal)
                        && !pickedSet.ContainsKey(ent.Handle))
                    {
                        alreadyIsolated++;
                        continue;
                    }
                    if (protectedLayers.ContainsKey(laUp) && !pickedSet.ContainsKey(ent.Handle))
                    {
                        protectedPluginHandles[ent.Handle] = true;
                        continue;
                    }
                    normList.Add(ent);
                    byHandle[ent.Handle] = ent;
                }
            }

            List<ImpurityEntity> pickedEnts = new List<ImpurityEntity>();
            foreach (string h in pickedSet.Keys)
            {
                ImpurityEntity pe;
                if (byHandle.TryGetValue(h, out pe))
                {
                    pickedEnts.Add(pe);
                }
            }

            ImpurityClassifyContext ctx = new ImpurityClassifyContext();
            if (pickedEnts.Count == 0)
            {
                ImpurityCleanupPlan emptyPlan = new ImpurityCleanupPlan();
                emptyPlan.CleanLayer = cleanLayer;
                emptyPlan.CleanOutputLayer = "";
                emptyPlan.CleanMode = cleanMode;
                emptyPlan.AlreadyIsolated = alreadyIsolated;
                emptyPlan.ProtectedPluginCount = protectedPluginHandles.Count;
                emptyPlan.EmptySelection = true;
                ctx.EmptyPlan = emptyPlan;
                return ctx;
            }

            ImpuritySampleBenchmarks bench = InduceSampleStyleBenchmarks(pickedEnts, normList);
            ctx.CleanLayer = cleanLayer;
            ctx.CleanOutputLayer = cleanOutputLayer;
            ctx.CleanMode = cleanMode;
            ctx.PickedSet = pickedSet;
            ctx.NormList = normList;
            ctx.AlreadyIsolated = alreadyIsolated;
            ctx.ProtectedPluginHandles = protectedPluginHandles;
            ctx.PickedEnts = pickedEnts;
            ctx.ClosedStyles = bench.ClosedStyles;
            ctx.OpenStyles = bench.OpenStyles;
            ctx.TextStyles = bench.TextStyles;
            ctx.InsertStyles = bench.InsertStyles;
            ctx.InsertBlocks = bench.InsertBlocks;
            ctx.ExplicitClutterTypes = bench.ExplicitClutterTypes;
            ctx.PickedStyles = bench.PickedStyles;
            ctx.PickedOpenLens = bench.PickedOpenLens;
            ctx.PickedOpenEnts = bench.PickedOpenEnts;
            ctx.PickedTexts = bench.PickedTexts;
            ctx.PickedTextHeights = bench.PickedTextHeights;
            ctx.PickedSmallCircle = bench.PickedSmallCircle;
            ctx.PickedSmallRect = bench.PickedSmallRect;
            ctx.RefContourDim = bench.RefContourDim;
            ctx.MinLoopDim = bench.MinLoopDim;
            return ctx;
        }
    }
}
