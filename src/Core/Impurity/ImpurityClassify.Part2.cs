using System;
using System.Collections.Generic;

namespace PureCS.Core.Impurity
{
    /// <summary>
    /// 1:1 port of src/impurity_cleanup_core_classify.py (lines 422-698):
    /// CleanupClassifyClosed and closed-shape micro/frame/glyph helpers.
    /// </summary>
    public static partial class ImpurityClassify
    {
        private sealed class AreaDescItem
        {
            public ImpurityEntity Ent;
            public int Order;

            public AreaDescItem(ImpurityEntity ent, int order)
            {
                Ent = ent;
                Order = order;
            }
        }

        private static int CompareAreaDesc(AreaDescItem a, AreaDescItem b)
        {
            if (a.Ent.Area > b.Ent.Area) return -1;
            if (a.Ent.Area < b.Ent.Area) return 1;
            if (a.Order < b.Order) return -1;
            if (a.Order > b.Order) return 1;
            return 0;
        }

        internal static int CountMicroNeighbors(
            Dictionary<ImpurityGridKey, List<ImpurityMicroEntry>> microGrid,
            ImpurityEntity ent,
            double radius)
        {
            if (microGrid == null || microGrid.Count == 0 || ent == null || !ent.HasBbox)
            {
                return 0;
            }
            double cx = (ent.Bbox.MinX + ent.Bbox.MaxX) * 0.5;
            double cy = (ent.Bbox.MinY + ent.Bbox.MaxY) * 0.5;
            int gx = (int)Math.Floor(cx / 25.0);
            int gy = (int)Math.Floor(cy / 25.0);
            double r2 = radius * radius;
            int cnt = 0;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    List<ImpurityMicroEntry> bucket;
                    if (!microGrid.TryGetValue(new ImpurityGridKey(gx + dx, gy + dy), out bucket))
                    {
                        continue;
                    }
                    for (int i = 0; i < bucket.Count; i++)
                    {
                        ImpurityMicroEntry me = bucket[i];
                        if (!string.Equals(me.Handle, ent.Handle, StringComparison.Ordinal))
                        {
                            double ddx = me.Cx - cx;
                            double ddy = me.Cy - cy;
                            if (ddx * ddx + ddy * ddy <= r2)
                            {
                                cnt++;
                            }
                        }
                    }
                }
            }
            return cnt;
        }

        private struct RectSizeKey : IEquatable<RectSizeKey>
        {
            public double W;
            public double H;

            public RectSizeKey(double w, double h)
            {
                W = w;
                H = h;
            }

            public bool Equals(RectSizeKey other)
            {
                return W == other.W && H == other.H;
            }

            public override bool Equals(object obj)
            {
                if (!(obj is RectSizeKey)) return false;
                return Equals((RectSizeKey)obj);
            }

            public override int GetHashCode()
            {
                return (W.GetHashCode() * 397) ^ H.GetHashCode();
            }
        }

        private struct ParentRectKey : IEquatable<ParentRectKey>
        {
            public string ParentHandle;
            public RectSizeKey Size;

            public ParentRectKey(string parentHandle, RectSizeKey size)
            {
                ParentHandle = parentHandle ?? "";
                Size = size;
            }

            public bool Equals(ParentRectKey other)
            {
                return string.Equals(ParentHandle, other.ParentHandle, StringComparison.Ordinal)
                    && Size.Equals(other.Size);
            }

            public override bool Equals(object obj)
            {
                if (!(obj is ParentRectKey)) return false;
                return Equals((ParentRectKey)obj);
            }

            public override int GetHashCode()
            {
                return (ParentHandle.GetHashCode() * 397) ^ Size.GetHashCode();
            }
        }

        // V2 Source: src/impurity_cleanup_core_classify.py:422-698 (_cleanup_classify_closed)
        internal static void CleanupClassifyClosed(ImpurityClassifyContext ctx)
        {
            Dictionary<string, bool> pickedSet = ctx.PickedSet;
            List<ImpurityEntity> normList = ctx.NormList;
            Dictionary<ImpurityStyle, bool> closedStyles = ctx.ClosedStyles;
            double refContourDim = ctx.RefContourDim;
            bool pickedSmallCircle = ctx.PickedSmallCircle;
            bool pickedSmallRect = ctx.PickedSmallRect;

            List<ImpurityEntity> closedCands = new List<ImpurityEntity>();
            for (int i = 0; i < normList.Count; i++)
            {
                ImpurityEntity e = normList[i];
                if (e.Family == "CLOSED" && ImpurityGeometry.StyleIn(e.Style, closedStyles))
                {
                    closedCands.Add(e);
                }
            }

            double glyphCap = refContourDim >= 35.0 ? Math.Min(22.0, refContourDim * 0.30) : 0.0;
            Dictionary<ImpurityGridKey, List<ImpurityMicroEntry>> microGrid =
                new Dictionary<ImpurityGridKey, List<ImpurityMicroEntry>>();
            if (glyphCap >= 3.0)
            {
                double gCell = 25.0;
                for (int i = 0; i < normList.Count; i++)
                {
                    ImpurityEntity e = normList[i];
                    if ((e.Family == "CLOSED" || e.Family == "OPEN") && e.Etype != "CIRCLE")
                    {
                        if (e.MaxDim > 0.0 && e.MaxDim <= glyphCap && e.HasBbox)
                        {
                            double cx = (e.Bbox.MinX + e.Bbox.MaxX) * 0.5;
                            double cy = (e.Bbox.MinY + e.Bbox.MaxY) * 0.5;
                            ImpurityGridKey gk = new ImpurityGridKey(
                                (int)Math.Floor(cx / gCell),
                                (int)Math.Floor(cy / gCell));
                            List<ImpurityMicroEntry> bucket;
                            if (!microGrid.TryGetValue(gk, out bucket))
                            {
                                bucket = new List<ImpurityMicroEntry>();
                                microGrid[gk] = bucket;
                            }
                            bucket.Add(new ImpurityMicroEntry(cx, cy, e.Handle));
                        }
                    }
                }
            }

            List<AreaDescItem> viableItems = new List<AreaDescItem>();
            double minParentDim = Math.Max(glyphCap, 5.0);
            for (int i = 0; i < closedCands.Count; i++)
            {
                ImpurityEntity e = closedCands[i];
                if (e.Area > 1.0 && e.HasBbox && e.MaxDim > minParentDim)
                {
                    viableItems.Add(new AreaDescItem(e, viableItems.Count));
                }
            }
            viableItems.Sort(CompareAreaDesc);
            List<ImpurityEntity> viableParents = new List<ImpurityEntity>(viableItems.Count);
            List<ImpurityBox> viableBoxes = new List<ImpurityBox>(viableItems.Count);
            for (int i = 0; i < viableItems.Count; i++)
            {
                viableParents.Add(viableItems[i].Ent);
                viableBoxes.Add(viableItems[i].Ent.Bbox);
            }

            Dictionary<string, string> parentOf = new Dictionary<string, string>(StringComparer.Ordinal);
            Dictionary<string, List<string>> childrenOf = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            ImpurityBboxGrid parentGrid = ImpurityGeometry.BuildBboxGrid(viableBoxes, null, 0.0, 64);

            for (int i = 0; i < closedCands.Count; i++)
            {
                ImpurityEntity child = closedCands[i];
                if (!child.HasBbox)
                {
                    continue;
                }
                ImpurityPoint probe;
                if (!ImpurityGeometry.TrySampleProbePoint(child, out probe))
                {
                    continue;
                }
                string bestParent = null;
                List<int> candIndices = ImpurityGeometry.QueryBboxGrid(
                    parentGrid,
                    new ImpurityBox(probe.X, probe.Y, probe.X, probe.Y),
                    0.25,
                    256);
                candIndices.Sort();
                for (int ci = candIndices.Count - 1; ci >= 0; ci--)
                {
                    ImpurityEntity par = viableParents[candIndices[ci]];
                    if (string.Equals(par.Handle, child.Handle, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    if (par.Area <= Math.Max(child.Area * 1.02, child.Area + 1.0))
                    {
                        continue;
                    }
                    if (!ImpurityGeometry.BboxStrictlyContains(par.Bbox, child.Bbox, 0.2))
                    {
                        continue;
                    }
                    if (ImpurityGeometry.PointInClosedEntity(probe.X, probe.Y, par))
                    {
                        bestParent = par.Handle;
                        break;
                    }
                }
                if (bestParent != null)
                {
                    parentOf[child.Handle] = bestParent;
                    List<string> kids;
                    if (!childrenOf.TryGetValue(bestParent, out kids))
                    {
                        kids = new List<string>();
                        childrenOf[bestParent] = kids;
                    }
                    kids.Add(child.Handle);
                }
            }

            Dictionary<string, ImpurityEntity> closedByH = new Dictionary<string, ImpurityEntity>(StringComparer.Ordinal);
            for (int i = 0; i < closedCands.Count; i++)
            {
                closedByH[closedCands[i].Handle] = closedCands[i];
            }

            Dictionary<string, bool> frameHandles = new Dictionary<string, bool>(StringComparer.Ordinal);
            double validPartMinDim = Math.Max(35.0, refContourDim * 0.35);
            for (int i = 0; i < viableParents.Count; i++)
            {
                ImpurityEntity par = viableParents[i];
                string ph = par.Handle;
                if (pickedSet.ContainsKey(ph))
                {
                    continue;
                }
                List<string> desc = new List<string>();
                List<string> stack = new List<string>();
                List<string> directKids;
                if (childrenOf.TryGetValue(ph, out directKids))
                {
                    for (int ki = 0; ki < directKids.Count; ki++)
                    {
                        stack.Add(directKids[ki]);
                    }
                }
                while (stack.Count > 0)
                {
                    int last = stack.Count - 1;
                    string ch = stack[last];
                    stack.RemoveAt(last);
                    desc.Add(ch);
                    List<string> grandKids;
                    if (childrenOf.TryGetValue(ch, out grandKids))
                    {
                        for (int gi = 0; gi < grandKids.Count; gi++)
                        {
                            stack.Add(grandKids[gi]);
                        }
                    }
                }
                if (desc.Count == 0)
                {
                    if (par.Nv <= 5 && par.Area >= 1.2e7 && par.MinDim >= 2100.0
                        && par.W * par.HDim > 0.0 && par.Area >= 0.90 * par.W * par.HDim)
                    {
                        int enclosedItems = 0;
                        for (int oi = 0; oi < normList.Count; oi++)
                        {
                            ImpurityEntity other = normList[oi];
                            if (string.Equals(other.Handle, ph, StringComparison.Ordinal) || !other.HasBbox)
                            {
                                continue;
                            }
                            if ((other.Family == "OPEN" || other.Family == "TEXT")
                                && ImpurityGeometry.BboxStrictlyContains(par.Bbox, other.Bbox, 1.0))
                            {
                                enclosedItems++;
                                if (enclosedItems >= 4)
                                {
                                    break;
                                }
                            }
                        }
                        if (enclosedItems >= 4)
                        {
                            frameHandles[ph] = true;
                        }
                    }
                    continue;
                }

                bool enclosesSmallerPicked = false;
                for (int di = 0; di < desc.Count; di++)
                {
                    string dh = desc[di];
                    ImpurityEntity de;
                    if (pickedSet.ContainsKey(dh) && closedByH.TryGetValue(dh, out de)
                        && de.Family == "CLOSED" && de.MaxDim < par.MaxDim * 0.72)
                    {
                        enclosesSmallerPicked = true;
                        break;
                    }
                }

                int substantialCount = 0;
                double kidsAreaSum = 0.0;
                double maxKidDim = 0.0;
                if (directKids != null)
                {
                    for (int ki = 0; ki < directKids.Count; ki++)
                    {
                        ImpurityEntity de;
                        if (closedByH.TryGetValue(directKids[ki], out de) && de.MaxDim >= validPartMinDim)
                        {
                            substantialCount++;
                            kidsAreaSum += de.Area;
                            if (de.MaxDim > maxKidDim)
                            {
                                maxKidDim = de.MaxDim;
                            }
                        }
                    }
                }

                bool isConcentricRingWall = (substantialCount == 1 && maxKidDim >= par.MaxDim * 0.68);
                if (isConcentricRingWall && !enclosesSmallerPicked)
                {
                    continue;
                }

                if (enclosesSmallerPicked && (par.MaxDim >= 1500.0 || substantialCount >= 2))
                {
                    frameHandles[ph] = true;
                }
                else if (substantialCount >= 2
                    && par.MaxDim >= Math.Max(1800.0, Math.Min(3200.0, refContourDim * 1.8))
                    && kidsAreaSum < par.Area * 0.75)
                {
                    frameHandles[ph] = true;
                }
                else if (par.Area >= 1.5e7 && par.MaxDim >= 4500.0
                    && substantialCount >= 1 && maxKidDim < par.MaxDim * 0.55)
                {
                    frameHandles[ph] = true;
                }
                else if (par.Nv <= 5 && par.Area >= 1.2e7 && par.MinDim >= 2100.0
                    && par.W * par.HDim > 0.0 && par.Area >= 0.90 * par.W * par.HDim)
                {
                    int enclosedItems = 0;
                    for (int oi = 0; oi < normList.Count; oi++)
                    {
                        ImpurityEntity other = normList[oi];
                        if (string.Equals(other.Handle, ph, StringComparison.Ordinal) || !other.HasBbox)
                        {
                            continue;
                        }
                        if ((other.Family == "CLOSED" || other.Family == "OPEN" || other.Family == "TEXT")
                            && ImpurityGeometry.BboxStrictlyContains(par.Bbox, other.Bbox, 1.0))
                        {
                            enclosedItems++;
                            if (enclosedItems >= 4)
                            {
                                break;
                            }
                        }
                    }
                    if (enclosedItems >= 4)
                    {
                        frameHandles[ph] = true;
                    }
                }
            }

            Dictionary<string, int> effDepth = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<string, string> enclosingValidOuter = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < closedCands.Count; i++)
            {
                string h = closedCands[i].Handle;
                if (frameHandles.ContainsKey(h))
                {
                    continue;
                }
                int d = 0;
                string cur;
                string outerAnc = null;
                if (parentOf.TryGetValue(h, out cur))
                {
                    while (cur != null)
                    {
                        if (!frameHandles.ContainsKey(cur))
                        {
                            d++;
                            outerAnc = cur;
                        }
                        string next;
                        cur = parentOf.TryGetValue(cur, out next) ? next : null;
                    }
                }
                effDepth[h] = d;
                if (outerAnc != null)
                {
                    enclosingValidOuter[h] = outerAnc;
                }
            }

            Dictionary<string, string> isolateReasons = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string fh in frameHandles.Keys)
            {
                isolateReasons[fh] = "enclosing_frame";
            }

            // Rule F2: Exploded Vector Text Glyphs & Micro Debris on CLOSED shapes
            for (int i = 0; i < closedCands.Count; i++)
            {
                ImpurityEntity e = closedCands[i];
                string h = e.Handle;
                if (pickedSet.ContainsKey(h) || isolateReasons.ContainsKey(h))
                {
                    continue;
                }
                if (refContourDim >= 20.0 && e.MaxDim < 1.2)
                {
                    isolateReasons[h] = "micro_sliver";
                    continue;
                }
                if (glyphCap >= 3.0 && e.MaxDim <= glyphCap && e.Etype != "CIRCLE")
                {
                    int nv = e.Nv;
                    double vDensity = (double)nv / Math.Max(e.Perim, 1.0);
                    int ed = 0;
                    effDepth.TryGetValue(h, out ed);
                    bool insideKept = ((ed % 2) == 1);
                    if (nv >= 9 && (vDensity >= 0.20 || e.MaxDim <= 14.0))
                    {
                        isolateReasons[h] = "outlined_glyph";
                        continue;
                    }
                    int nb = CountMicroNeighbors(microGrid, e, 30.0);
                    if (nb >= 5 && (!insideKept || nv >= 6))
                    {
                        isolateReasons[h] = "outlined_glyph";
                        continue;
                    }
                }
            }

            // Rule F3: External Repeated Micro-Circle Clusters
            if (refContourDim >= 40.0 && !pickedSmallCircle)
            {
                double microCircCap = Math.Min(22.0, refContourDim * 0.25);
                Dictionary<double, List<string>> extCirclesByDiam = new Dictionary<double, List<string>>();
                for (int i = 0; i < closedCands.Count; i++)
                {
                    ImpurityEntity e = closedCands[i];
                    string h = e.Handle;
                    if (pickedSet.ContainsKey(h) || isolateReasons.ContainsKey(h))
                    {
                        continue;
                    }
                    bool isCirc = e.Etype == "CIRCLE" || (
                        e.Nv == 2 && e.Bulges.Count >= 2 && Math.Abs(Math.Abs(e.Bulges[0]) - 1.0) < 0.05);
                    if (!isCirc)
                    {
                        continue;
                    }
                    int ed = 0;
                    effDepth.TryGetValue(h, out ed);
                    if (e.MaxDim <= microCircCap && (ed % 2) == 0)
                    {
                        double dk = Math.Round(e.MaxDim, 1);
                        List<string> list;
                        if (!extCirclesByDiam.TryGetValue(dk, out list))
                        {
                            list = new List<string>();
                            extCirclesByDiam[dk] = list;
                        }
                        list.Add(h);
                    }
                }
                foreach (List<string> hList in extCirclesByDiam.Values)
                {
                    if (hList.Count >= 6)
                    {
                        for (int i = 0; i < hList.Count; i++)
                        {
                            isolateReasons[hList[i]] = "external_micro_circle";
                        }
                    }
                }
            }

            // Rule F3b: Repeated Micro Accessory Squares/Rectangles
            if (refContourDim >= 40.0 && !pickedSmallRect)
            {
                double microRectCap = Math.Min(22.0, refContourDim * 0.15);
                Dictionary<ParentRectKey, List<string>> rectsByParent = new Dictionary<ParentRectKey, List<string>>();
                Dictionary<RectSizeKey, List<string>> rectsGlobal = new Dictionary<RectSizeKey, List<string>>();
                for (int i = 0; i < closedCands.Count; i++)
                {
                    ImpurityEntity e = closedCands[i];
                    string h = e.Handle;
                    if (pickedSet.ContainsKey(h) || isolateReasons.ContainsKey(h))
                    {
                        continue;
                    }
                    if (e.Etype == "CIRCLE")
                    {
                        continue;
                    }
                    if (e.MaxDim > microRectCap || (e.Nv != 4 && e.Nv != 5))
                    {
                        continue;
                    }
                    bool hasArc = false;
                    for (int bi = 0; bi < e.Bulges.Count; bi++)
                    {
                        if (Math.Abs(e.Bulges[bi]) >= 0.05)
                        {
                            hasArc = true;
                            break;
                        }
                    }
                    if (hasArc)
                    {
                        continue;
                    }
                    RectSizeKey sizeKey = new RectSizeKey(Math.Round(e.W, 1), Math.Round(e.HDim, 1));
                    List<string> gList;
                    if (!rectsGlobal.TryGetValue(sizeKey, out gList))
                    {
                        gList = new List<string>();
                        rectsGlobal[sizeKey] = gList;
                    }
                    gList.Add(h);
                    string parH;
                    if (enclosingValidOuter.TryGetValue(h, out parH))
                    {
                        ParentRectKey pk = new ParentRectKey(parH, sizeKey);
                        List<string> pList;
                        if (!rectsByParent.TryGetValue(pk, out pList))
                        {
                            pList = new List<string>();
                            rectsByParent[pk] = pList;
                        }
                        pList.Add(h);
                    }
                }
                foreach (List<string> hList in rectsByParent.Values)
                {
                    if (hList.Count >= 4)
                    {
                        for (int i = 0; i < hList.Count; i++)
                        {
                            isolateReasons[hList[i]] = "micro_accessory_rect";
                        }
                    }
                }
                foreach (List<string> hList in rectsGlobal.Values)
                {
                    if (hList.Count >= 6)
                    {
                        for (int i = 0; i < hList.Count; i++)
                        {
                            if (!isolateReasons.ContainsKey(hList[i]))
                            {
                                isolateReasons[hList[i]] = "micro_accessory_rect";
                            }
                        }
                    }
                }
            }

            List<ImpurityEntity> keptClosedEnts = new List<ImpurityEntity>();
            List<ImpurityBox> keptClosedBboxes = new List<ImpurityBox>();
            for (int i = 0; i < closedCands.Count; i++)
            {
                ImpurityEntity e = closedCands[i];
                if (!isolateReasons.ContainsKey(e.Handle) && e.HasBbox)
                {
                    keptClosedEnts.Add(e);
                    keptClosedBboxes.Add(e.Bbox);
                }
            }

            Dictionary<string, List<ImpurityEntity>> keptHolesOf =
                new Dictionary<string, List<ImpurityEntity>>(StringComparer.Ordinal);
            for (int i = 0; i < keptClosedEnts.Count; i++)
            {
                ImpurityEntity ke = keptClosedEnts[i];
                string kh = ke.Handle;
                int ked = 0;
                effDepth.TryGetValue(kh, out ked);
                if ((ked % 2) == 0)
                {
                    List<string> kids;
                    if (!childrenOf.TryGetValue(kh, out kids))
                    {
                        continue;
                    }
                    List<ImpurityEntity> holes = new List<ImpurityEntity>();
                    for (int ki = 0; ki < kids.Count; ki++)
                    {
                        string ch = kids[ki];
                        ImpurityEntity ce;
                        if (!isolateReasons.ContainsKey(ch) && closedByH.TryGetValue(ch, out ce))
                        {
                            int ced = 0;
                            effDepth.TryGetValue(ch, out ced);
                            if (ce.HasBbox && (ced % 2) == 1)
                            {
                                holes.Add(ce);
                            }
                        }
                    }
                    if (holes.Count > 0)
                    {
                        keptHolesOf[kh] = holes;
                    }
                }
            }

            ctx.IsolateReasons = isolateReasons;
            ctx.KeptClosedEnts = keptClosedEnts;
            ctx.KeptClosedBboxes = keptClosedBboxes;
            ctx.KeptHolesOf = keptHolesOf;
            ctx.EffDepth = effDepth;
            ctx.MicroGrid = microGrid;
            ctx.GlyphCap = glyphCap;
        }
    }
}
