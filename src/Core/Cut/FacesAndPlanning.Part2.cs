using System;
using System.Collections.Generic;

namespace PureCS.Core.Cut
{
    public static partial class FacesAndPlanning
    {
        private struct SegCacheEntry
        {
            public double X0, X1, Y0, Y1;
            public CutPoint P1, P2;
            public SegCacheEntry(double x0, double x1, double y0, double y1, CutPoint p1, CutPoint p2)
            { X0 = x0; X1 = x1; Y0 = y0; Y1 = y1; P1 = p1; P2 = p2; }
        }

        private struct IndexedDouble
        {
            public int Index;
            public double Value;
            public IndexedDouble(int index, double value) { Index = index; Value = value; }
        }

        private struct ChainNode
        {
            public double T;
            public int NodeId;
            public ChainNode(double t, int nodeId) { T = t; NodeId = nodeId; }
        }

        private struct IndexedChainNode
        {
            public int Index;
            public ChainNode Item;
            public IndexedChainNode(int index, ChainNode item) { Index = index; Item = item; }
        }

        private struct IndexedRawMark
        {
            public int Index;
            public double T;
            public int NodeId;
            public IndexedRawMark(int index, double t, int nodeId) { Index = index; T = t; NodeId = nodeId; }
        }

        private struct FaceCandidate
        {
            public List<CutPoint> Pts;
            public List<double> Bl;
            public List<bool> Cut;
            public double Area, Sa;
            public FaceCandidate(List<CutPoint> pts, List<double> bl, List<bool> cut, double area, double sa)
            { Pts = pts; Bl = bl; Cut = cut; Area = area; Sa = sa; }
        }

        private static int CompareSegCacheByX0(SegCacheEntry a, SegCacheEntry b) { return a.X0.CompareTo(b.X0); }

        private static int CompareIndexedDoubleDesc(IndexedDouble a, IndexedDouble b)
        {
            int c = b.Value.CompareTo(a.Value);
            return c != 0 ? c : a.Index.CompareTo(b.Index);
        }

        private static int CompareIndexedDoubleAsc(IndexedDouble a, IndexedDouble b)
        {
            int c = a.Value.CompareTo(b.Value);
            return c != 0 ? c : a.Index.CompareTo(b.Index);
        }

        private static int CompareIndexedChainNode(IndexedChainNode a, IndexedChainNode b)
        {
            int c = a.Item.T.CompareTo(b.Item.T);
            return c != 0 ? c : a.Index.CompareTo(b.Index);
        }

        private static int CompareIndexedRawMark(IndexedRawMark a, IndexedRawMark b)
        {
            int c = a.T.CompareTo(b.T);
            return c != 0 ? c : a.Index.CompareTo(b.Index);
        }

        private static CutPoint GroupSample(CutLoop loop)
        {
            CutPoint p = loop.V[0];
            CutPoint q = loop.V[1 % loop.V.Count];
            double b = loop.B[0];
            return Math.Abs(b) > 1e-12
                ? CurvesAndHits.ArcMid(p, q, b)
                : new CutPoint((p.X + q.X) / 2.0, (p.Y + q.Y) / 2.0);
        }

        private static List<SegCacheEntry> GetOutlineSegments(
            CutLoop loop, Dictionary<string, List<SegCacheEntry>> segmentCache)
        {
            string key = loop.Handle;
            List<SegCacheEntry> cached;
            if (segmentCache.TryGetValue(key, out cached)) return cached;
            List<SegCacheEntry> result = new List<SegCacheEntry>();
            List<CutPoint> points = loop.V;
            List<double> bulges = loop.B;
            int n = points.Count;
            for (int i = 0; i < n; i++)
            {
                List<CutPoint> polyline = OffsetAndPaths.ArcPolyTol(
                    points[i], points[(i + 1) % n], bulges[i], 0.05, 10);
                for (int k = 0; k < polyline.Count - 1; k++)
                {
                    CutPoint p1 = polyline[k], p2 = polyline[k + 1];
                    result.Add(new SegCacheEntry(
                        Math.Min(p1.X, p2.X), Math.Max(p1.X, p2.X),
                        Math.Min(p1.Y, p2.Y), Math.Max(p1.Y, p2.Y), p1, p2));
                }
            }
            result.Sort(CompareSegCacheByX0);
            segmentCache[key] = result;
            return result;
        }

        private static bool GroupCovers(
            int bi, int ai, IList<CutLoop> loops, IList<CutBBox> boxes,
            Dictionary<string, List<SegCacheEntry>> segmentCache)
        {
            CutLoop outer = loops[bi], inner = loops[ai];
            if (inner.Area >= outer.Area * 0.999) return false;
            CutBBox bb = boxes[bi], ab = boxes[ai];
            if (ab.MinX < bb.MinX - 1e-6 || ab.MinY < bb.MinY - 1e-6 ||
                ab.MaxX > bb.MaxX + 1e-6 || ab.MaxY > bb.MaxY + 1e-6) return false;
            List<SegCacheEntry> outerSegments = GetOutlineSegments(outer, segmentCache);
            List<SegCacheEntry> innerSegments = GetOutlineSegments(inner, segmentCache);
            int mOut = outerSegments.Count;
            for (int i = 0; i < innerSegments.Count; i++)
            {
                SegCacheEntry aSeg = innerSegments[i];
                for (int j = 0; j < mOut; j++)
                {
                    SegCacheEntry bSeg = outerSegments[j];
                    if (bSeg.X0 > aSeg.X1) break;
                    if (bSeg.X1 < aSeg.X0) continue;
                    if (!(aSeg.Y1 < bSeg.Y0 || bSeg.Y1 < aSeg.Y0) &&
                        OffsetAndPaths.SegCross(aSeg.P1, aSeg.P2, bSeg.P1, bSeg.P2).HasValue) return false;
                }
            }
            bool interiorOk = false;
            List<CutPoint> av = inner.V;
            List<double> abul = inner.B;
            int an = av.Count;
            for (int idxP = 0; idxP < an; idxP++)
            {
                CutPoint vp = av[idxP], vq = av[(idxP + 1) % an];
                double vb = abul[idxP];
                CutPoint mp = Math.Abs(vb) > 1e-12
                    ? CurvesAndHits.ArcMid(vp, vq, vb)
                    : new CutPoint((vp.X + vq.X) * 0.5, (vp.Y + vq.Y) * 0.5);
                for (int t = 0; t < 2; t++)
                {
                    CutPoint testPt = t == 0 ? vp : mp;
                    if (CurvesAndHits.DistToOutline(testPt, outer.V, outer.B) <= 1e-4) continue;
                    if (!CurvesAndHits.InsidePoly(testPt, outer.V, outer.B, 64)) return false;
                    interiorOk = true;
                }
            }
            return interiorOk || CurvesAndHits.InsidePoly(GroupSample(inner), outer.V, outer.B, 64);
        }

        private static CutRingPlanResult ShiftRingPlanResult(CutRingPlanResult res, double ox, double oy)
        {
            if (res == null || (Math.Abs(ox) < 1e-12 && Math.Abs(oy) < 1e-12)) return res;
            CutPlanResult wrapper = new CutPlanResult();
            wrapper.Pieces = res.Pieces;
            OffsetAndPaths.ShiftPlanResult(wrapper, ox, oy);
            res.Pieces = wrapper.Pieces;
            return res;
        }

        // V2 Source: src/core/cut/faces_and_planning.py:502-675 (group_shapes)
        public static List<CutShapeGroup> GroupShapes(
            IList<string> handles,
            IDictionary<string, CutEntity> ents,
            bool verbose,
            CutLogDelegate logFn)
        {
            CutLogDelegate log = logFn != null ? logFn : new CutLogDelegate(NoopLog);
            List<CutLoop> rawLoops = new List<CutLoop>();
            for (int hi = 0; hi < handles.Count; hi++)
            {
                string h = handles[hi];
                CutEntity e;
                if (ents == null || !ents.TryGetValue(h, out e) || e == null) continue;
                double a = AcutGeometry.AreaExact(e.Points, e.Bulges);
                if (a <= 1e-6)
                {
                    if (verbose) log("  跳过 " + h + "：面积≈0，不是实体轮廓");
                    continue;
                }
                rawLoops.Add(new CutLoop(h, new List<CutPoint>(e.Points), new List<double>(e.Bulges), a));
            }

            List<CutBBox> rawBoxes = new List<CutBBox>(rawLoops.Count);
            for (int i = 0; i < rawLoops.Count; i++)
            {
                rawBoxes.Add(CurvesAndHits.BboxExact(rawLoops[i].V, rawLoops[i].B));
            }
            List<CutLoop> loops = new List<CutLoop>();
            List<CutBBox> boxes = new List<CutBBox>();
            for (int i = 0; i < rawLoops.Count; i++)
            {
                CutLoop loop = rawLoops[i];
                CutBBox bx = rawBoxes[i];
                if (IsDrawingFrameLoop(loop, bx, rawBoxes, i))
                {
                    if (verbose)
                    {
                        log(Fmt("  跳过图框 {0}：面积 {1:F1} 平方米（{2:F0}×{3:F0} mm），不吞并内部零件",
                            loop.Handle, loop.Area / 1.0e6, bx.MaxX - bx.MinX, bx.MaxY - bx.MinY));
                    }
                    continue;
                }
                loops.Add(loop);
                boxes.Add(bx);
            }

            if (loops.Count <= 1)
            {
                List<CutShapeGroup> single = new List<CutShapeGroup>(loops.Count);
                for (int i = 0; i < loops.Count; i++)
                {
                    single.Add(new CutShapeGroup(loops[i].Handle, new List<string>()));
                }
                return single;
            }

            double maxAbs = 0.0;
            for (int i = 0; i < boxes.Count; i++)
            {
                double m = MaxAbsBBox(boxes[i]);
                if (m > maxAbs)
                {
                    maxAbs = m;
                }
            }
            if (maxAbs > CurvesAndHits.ORIGIN_SHIFT_THRESHOLD)
            {
                double minX = boxes[0].MinX;
                double minY = boxes[0].MinY;
                double maxX = boxes[0].MaxX;
                double maxY = boxes[0].MaxY;
                for (int i = 1; i < boxes.Count; i++)
                {
                    if (boxes[i].MinX < minX) minX = boxes[i].MinX;
                    if (boxes[i].MinY < minY) minY = boxes[i].MinY;
                    if (boxes[i].MaxX > maxX) maxX = boxes[i].MaxX;
                    if (boxes[i].MaxY > maxY) maxY = boxes[i].MaxY;
                }
                double ox = 0.5 * (minX + maxX);
                double oy = 0.5 * (minY + maxY);
                List<CutLoop> shiftedLoops = new List<CutLoop>(loops.Count);
                List<CutBBox> shiftedBoxes = new List<CutBBox>(loops.Count);
                for (int i = 0; i < loops.Count; i++)
                {
                    List<CutPoint> sv = ShiftPointsLocal(loops[i].V, ox, oy);
                    CutLoop sl = new CutLoop(loops[i].Handle, sv, loops[i].B, loops[i].Area);
                    shiftedLoops.Add(sl);
                    shiftedBoxes.Add(CurvesAndHits.BboxExact(sv, sl.B));
                }
                loops = shiftedLoops;
                boxes = shiftedBoxes;
            }

            Dictionary<string, List<SegCacheEntry>> segmentCache = new Dictionary<string, List<SegCacheEntry>>(StringComparer.Ordinal);
            List<IndexedDouble> orderList = new List<IndexedDouble>(loops.Count);
            for (int i = 0; i < loops.Count; i++)
            {
                orderList.Add(new IndexedDouble(i, loops[i].Area));
            }
            orderList.Sort(CompareIndexedDoubleDesc);

            Dictionary<int, int> parent = new Dictionary<int, int>();
            for (int posA = 0; posA < orderList.Count; posA++)
            {
                int ai = orderList[posA].Index;
                CutBBox ab = boxes[ai];
                for (int posB = posA - 1; posB >= 0; posB--)
                {
                    int bi = orderList[posB].Index;
                    CutBBox bb = boxes[bi];
                    if (ab.MinX < bb.MinX - 1e-6 || ab.MinY < bb.MinY - 1e-6 ||
                        ab.MaxX > bb.MaxX + 1e-6 || ab.MaxY > bb.MaxY + 1e-6)
                    {
                        continue;
                    }
                    if (GroupCovers(bi, ai, loops, boxes, segmentCache))
                    {
                        parent[ai] = bi;
                        break;
                    }
                }
            }

            Dictionary<int, int> depthCache = new Dictionary<int, int>();
            for (int i = 0; i < loops.Count; i++)
            {
                if (depthCache.ContainsKey(i))
                {
                    continue;
                }
                List<int> chain = new List<int>();
                int current = i;
                while (parent.ContainsKey(current) && !depthCache.ContainsKey(current))
                {
                    chain.Add(current);
                    current = parent[current];
                }
                int baseDepth = 0;
                int existingDepth;
                if (depthCache.TryGetValue(current, out existingDepth))
                {
                    baseDepth = existingDepth;
                }
                while (chain.Count > 0)
                {
                    int node = chain[chain.Count - 1];
                    chain.RemoveAt(chain.Count - 1);
                    baseDepth += 1;
                    depthCache[node] = baseDepth;
                }
                if (!depthCache.ContainsKey(i))
                {
                    depthCache[i] = baseDepth;
                }
            }

            Dictionary<int, List<int>> children = new Dictionary<int, List<int>>();
            foreach (KeyValuePair<int, int> kv in parent)
            {
                List<int> list;
                if (!children.TryGetValue(kv.Value, out list))
                {
                    list = new List<int>();
                    children[kv.Value] = list;
                }
                list.Add(kv.Key);
            }

            List<CutShapeGroup> shapes = new List<CutShapeGroup>();
            for (int i = 0; i < loops.Count; i++)
            {
                CutLoop loop = loops[i];
                if ((depthCache[i] % 2) != 0)
                {
                    continue;
                }
                List<string> holes = new List<string>();
                List<int> childIndices;
                if (children.TryGetValue(i, out childIndices))
                {
                    childIndices.Sort();
                    for (int ci = 0; ci < childIndices.Count; ci++)
                    {
                        holes.Add(loops[childIndices[ci]].Handle);
                    }
                }
                shapes.Add(new CutShapeGroup(loop.Handle, holes));
                if (holes.Count > 0 && verbose)
                {
                    log("  环形图形：外圈 " + loop.Handle + " + 内圈 " + string.Join("、", holes.ToArray()));
                }
            }
            int deepCount = 0;
            foreach (KeyValuePair<int, int> kv in depthCache)
            {
                if (kv.Value >= 2)
                {
                    deepCount += 1;
                }
            }
            if (deepCount > 0 && verbose)
            {
                log(Fmt("  检测到 {0} 个孔中岛轮廓，已按嵌套层级分别成组", deepCount));
            }
            return shapes;
        }

        public static List<CutShapeGroup> GroupShapes(IList<string> handles, IDictionary<string, CutEntity> ents)
        {
            return GroupShapes(handles, ents, true, null);
        }

        // V2 Source: src/core/cut/faces_and_planning.py:678-712 (plan_ring)
        public static CutRingPlanResult PlanRing(
            CutShapeGroup shape,
            IDictionary<string, CutEntity> ents,
            IList<CutTie> ties,
            bool verbose,
            CutTieGrid tieGrid,
            CutPlanConfig cfg,
            CutLogDelegate logFn,
            CutOverMmDelegate overMmFn,
            CutFaultHookDelegate faultHook)
        {
            List<string> hs = new List<string>();
            hs.Add(shape.Outer);
            if (shape.Holes != null)
            {
                for (int i = 0; i < shape.Holes.Count; i++)
                {
                    hs.Add(shape.Holes[i]);
                }
            }
            CutEntity outerE;
            if (ents != null && ents.TryGetValue(hs[0], out outerE) && outerE != null && outerE.Closed)
            {
                CutBBox rawBb = CurvesAndHits.BboxExact(outerE.Points, outerE.Bulges);
                if (MaxAbsBBox(rawBb) > CurvesAndHits.ORIGIN_SHIFT_THRESHOLD)
                {
                    double ox = 0.5 * (rawBb.MinX + rawBb.MaxX);
                    double oy = 0.5 * (rawBb.MinY + rawBb.MaxY);
                    Dictionary<string, CutEntity> localEnts = new Dictionary<string, CutEntity>(StringComparer.Ordinal);
                    for (int i = 0; i < hs.Count; i++)
                    {
                        string h = hs[i];
                        CutEntity e;
                        if (ents.TryGetValue(h, out e) && e != null)
                        {
                            CutEntity le = e.Clone();
                            le.Points = ShiftPointsLocal(e.Points, ox, oy);
                            localEnts[h] = le;
                        }
                    }
                    CutPlanConfig effCfg = cfg != null ? cfg : DEFAULT_CFG;
                    double mg = effCfg.BboxMargin + CurvesAndHits.TIE_EXTEND_MM;
                    IList<CutTie> nearSrc = tieGrid != null
                        ? (IList<CutTie>)OffsetAndPaths.QueryTieGrid(ties, tieGrid, rawBb, mg)
                        : ties;
                    List<CutTie> nearTies = new List<CutTie>();
                    for (int i = 0; i < nearSrc.Count; i++)
                    {
                        CutTie t = nearSrc[i];
                        CutBBox tbb = t.HasBb ? t.Bb : OffsetAndPaths.TieBbox(t);
                        if (!(tbb.MinX > rawBb.MaxX + mg || tbb.MaxX < rawBb.MinX - mg ||
                              tbb.MinY > rawBb.MaxY + mg || tbb.MaxY < rawBb.MinY - mg))
                        {
                            nearTies.Add(t);
                        }
                    }
                    List<CutTie> localTies = OffsetAndPaths.ShiftTiesLocal(nearTies, ox, oy);
                    CutRingPlanResult res = PlanRingLocal(
                        shape, localEnts, localTies, verbose, null, cfg, logFn, overMmFn, faultHook);
                    return ShiftRingPlanResult(res, ox, oy);
                }
            }
            return PlanRingLocal(shape, ents, ties, verbose, tieGrid, cfg, logFn, overMmFn, faultHook);
        }

        public static CutRingPlanResult PlanRing(
            CutShapeGroup shape,
            IDictionary<string, CutEntity> ents,
            IList<CutTie> ties)
        {
            return PlanRing(shape, ents, ties, true, null, null, null, null, null);
        }

        // V2 Source: src/core/cut/faces_and_planning.py:715-1071 (_plan_ring_local)
        public static CutRingPlanResult PlanRingLocal(
            CutShapeGroup shape,
            IDictionary<string, CutEntity> ents,
            IList<CutTie> ties,
            bool verbose,
            CutTieGrid tieGrid,
            CutPlanConfig cfg,
            CutLogDelegate logFn,
            CutOverMmDelegate overMmFn,
            CutFaultHookDelegate faultHook)
        {
            CutPlanConfig effCfg = cfg != null ? cfg : DEFAULT_CFG;
            CutLogDelegate log = logFn != null ? logFn : new CutLogDelegate(NoopLog);
            List<string> hs = new List<string>();
            hs.Add(shape.Outer);
            if (shape.Holes != null)
            {
                for (int i = 0; i < shape.Holes.Count; i++)
                {
                    hs.Add(shape.Holes[i]);
                }
            }
            List<CutLoop> loops = new List<CutLoop>(hs.Count);
            for (int i = 0; i < hs.Count; i++)
            {
                string h = hs[i];
                CutEntity e;
                if (ents == null || !ents.TryGetValue(h, out e) || e == null)
                {
                    throw new InvalidOperationException("找不到对象 " + h);
                }
                if (!e.Closed)
                {
                    throw new InvalidOperationException(h + " 不是闭合轮廓");
                }
                CutSanitizeResult san = OffsetAndPaths.SanitizeClosedContour(e.Points, e.Bulges);
                loops.Add(new CutLoop(h, san.Points, san.Bulges, AcutGeometry.AreaExact(san.Points, san.Bulges)));
            }
            double aOuter = loops[0].Area;
            double aHole = 0.0;
            for (int i = 1; i < loops.Count; i++)
            {
                aHole += loops[i].Area;
            }
            double aNet = aOuter - aHole;
            if (aNet <= 0.0)
            {
                throw new InvalidOperationException("孔洞比外圈还大，面积算不过来");
            }
            if (verbose)
            {
                List<string> holeNames = hs.GetRange(1, hs.Count - 1);
                string holeStr = holeNames.Count > 0 ? string.Join("、", holeNames.ToArray()) : "无";
                log(Fmt("  {0} + 内圈 {1} | 外圈 {2:F3} 孔洞 {3:F3} 净面积 {4:F3}",
                    hs[0], holeStr, aOuter, aHole, aNet));
            }

            List<CutRingChord> chords = RingChords(ties, loops, verbose, tieGrid, effCfg, log);
            if (chords.Count == 0)
            {
                return null;
            }
            List<List<CutBBox>> loopEdgeBbs = new List<List<CutBBox>>(loops.Count);
            List<CutBBox> loopBbs = new List<CutBBox>(loops.Count);
            for (int li = 0; li < loops.Count; li++)
            {
                List<CutPoint> V = loops[li].V;
                List<double> B = loops[li].B;
                int n = V.Count;
                List<CutBBox> ebbs = new List<CutBBox>(n);
                for (int si = 0; si < n; si++)
                {
                    ebbs.Add(AcutGeometry.SegBboxExact(V[si], V[(si + 1) % n], B[si]));
                }
                loopEdgeBbs.Add(ebbs);
                if (ebbs.Count > 0)
                {
                    double minX = ebbs[0].MinX;
                    double minY = ebbs[0].MinY;
                    double maxX = ebbs[0].MaxX;
                    double maxY = ebbs[0].MaxY;
                    for (int si = 1; si < ebbs.Count; si++)
                    {
                        if (ebbs[si].MinX < minX) minX = ebbs[si].MinX;
                        if (ebbs[si].MinY < minY) minY = ebbs[si].MinY;
                        if (ebbs[si].MaxX > maxX) maxX = ebbs[si].MaxX;
                        if (ebbs[si].MaxY > maxY) maxY = ebbs[si].MaxY;
                    }
                    loopBbs.Add(new CutBBox(minX, minY, maxX, maxY));
                }
                else
                {
                    loopBbs.Add(new CutBBox(0.0, 0.0, 0.0, 0.0));
                }
            }
            for (int ci = 0; ci < chords.Count; ci++)
            {
                CutRingChord c = chords[ci];
                c.On = new List<CutLoopRef>(2);
                for (int side = 0; side < 2; side++)
                {
                    CutPoint pt = side == 0 ? c.P0 : c.P1;
                    CutLoopOfResult? resOpt = LoopOf(pt, loops, loopEdgeBbs, loopBbs);
                    if (!resOpt.HasValue)
                    {
                        throw new InvalidOperationException("切割线端点找不到对应轮廓");
                    }
                    CutLoopOfResult res = resOpt.Value;
                    if (res.Dist > 1.0)
                    {
                        throw new InvalidOperationException(Fmt("切割线端点离轮廓 {0:F2}mm，接不上", res.Dist));
                    }
                    c.On.Add(new CutLoopRef(res.LoopIndex, res.SegIndex, res.T));
                }
            }

            List<string> uncutHoles = new List<string>();
            List<int> cutHoleIndices = new List<int>();
            for (int li = 1; li < loops.Count; li++)
            {
                bool touched = false;
                for (int ci = 0; ci < chords.Count; ci++)
                {
                    if (chords[ci].On[0].LoopIndex == li || chords[ci].On[1].LoopIndex == li)
                    {
                        touched = true;
                        break;
                    }
                }
                if (touched)
                {
                    cutHoleIndices.Add(li);
                }
                else
                {
                    uncutHoles.Add(loops[li].Handle);
                }
            }
            if (uncutHoles.Count > 0)
            {
                if (cutHoleIndices.Count == 0)
                {
                    if (faultHook != null)
                    {
                        faultHook(uncutHoles, hs[0], ents);
                    }
                    throw new InvalidOperationException(
                        "内圈 " + uncutHoles[0] + " 没有被任何切割线穿过：切出来的块会把中间" +
                        "的孔洞当成材料，面积对不上。把切割线画到穿过内圈再切。");
                }
                if (verbose)
                {
                    log("  部分内圈未被切割线穿过（" + string.Join("、", uncutHoles.ToArray()) +
                        "），仅对被切内圈做环形规划，其余安装孔原样保留");
                }
                List<string> subHoles = new List<string>(cutHoleIndices.Count);
                for (int i = 0; i < cutHoleIndices.Count; i++)
                {
                    subHoles.Add(loops[cutHoleIndices[i]].Handle);
                }
                CutShapeGroup subShape = new CutShapeGroup(hs[0], subHoles);
                return PlanRingLocal(subShape, ents, ties, verbose, tieGrid, effCfg, log, overMmFn, faultHook);
            }
            if (verbose)
            {
                log(Fmt("  切割弦 {0} 条", chords.Count));
            }

            // ---- 节点 / 边 ----
            CutNodeIndex nidx = new CutNodeIndex(null, 1e-4, 1e-3);
            List<CutPoint> nodes = nidx.Nodes;
            List<CutEdge> edges = new List<CutEdge>();
            for (int li = 0; li < loops.Count; li++)
            {
                List<CutPoint> V = loops[li].V;
                List<double> B = loops[li].B;
                int n = V.Count;
                Dictionary<int, List<IndexedChainNode>> onseg = new Dictionary<int, List<IndexedChainNode>>();
                for (int ci = 0; ci < chords.Count; ci++)
                {
                    CutRingChord c = chords[ci];
                    for (int side = 0; side < 2; side++)
                    {
                        CutLoopRef lr = c.On[side];
                        if (lr.LoopIndex != li)
                        {
                            continue;
                        }
                        List<IndexedChainNode> segList;
                        if (!onseg.TryGetValue(lr.SegIndex, out segList))
                        {
                            segList = new List<IndexedChainNode>();
                            onseg[lr.SegIndex] = segList;
                        }
                        int nidVal = nidx.GetOrAdd(side == 0 ? c.P0 : c.P1);
                        segList.Add(new IndexedChainNode(segList.Count, new ChainNode(lr.T, nidVal)));
                    }
                }
                for (int i = 0; i < n; i++)
                {
                    List<ChainNode> rawChain = new List<ChainNode>();
                    rawChain.Add(new ChainNode(0.0, nidx.GetOrAdd(V[i])));
                    List<IndexedChainNode> segList;
                    if (onseg.TryGetValue(i, out segList))
                    {
                        segList.Sort(CompareIndexedChainNode);
                        for (int k = 0; k < segList.Count; k++) rawChain.Add(segList[k].Item);
                    }
                    rawChain.Add(new ChainNode(1.0, nidx.GetOrAdd(V[(i + 1) % n])));
                    List<ChainNode> chain = new List<ChainNode>();
                    chain.Add(rawChain[0]);
                    for (int k = 1; k < rawChain.Count; k++)
                    {
                        if (rawChain[k].NodeId == chain[chain.Count - 1].NodeId) continue;
                        chain.Add(rawChain[k]);
                    }
                    if (chain.Count >= 2)
                        chain[chain.Count - 1] = new ChainNode(1.0, chain[chain.Count - 1].NodeId);
                    else if (chain[0].NodeId != rawChain[rawChain.Count - 1].NodeId)
                        chain.Add(new ChainNode(1.0, rawChain[rawChain.Count - 1].NodeId));
                    for (int k = 0; k < chain.Count - 1; k++)
                    {
                        double ta = chain[k].T, tb = chain[k + 1].T;
                        int na = chain[k].NodeId, nb = chain[k + 1].NodeId;
                        if (tb - ta < 1e-9 || na == nb) continue;
                        CutEdge edge = new CutEdge(na, nb, false);
                        edge.Bulge = CurvesAndHits.BulgeFrac(B[i], tb - ta);
                        edges.Add(edge);
                    }
                }
            }

            // ---- 弦-弦交叉：交点进节点表，两条弦各在交点处断开 ----
            List<List<CutPoint>> chPl = new List<List<CutPoint>>(chords.Count);
            List<double> chBul = new List<double>(chords.Count);
            List<CutBBox> chBb = new List<CutBBox>(chords.Count);
            for (int ci = 0; ci < chords.Count; ci++)
            {
                CutRingChord c = chords[ci];
                double cb = c.Bulge;
                chBul.Add(cb);
                if (Math.Abs(cb) >= 1e-12)
                {
                    List<CutPoint> pl = new List<CutPoint>(2);
                    pl.Add(c.P0);
                    pl.Add(c.P1);
                    chPl.Add(pl);
                    chBb.Add(AcutGeometry.SegBboxExact(c.P0, c.P1, cb));
                }
                else
                {
                    List<CutPoint> pl = c.Path;
                    if (pl == null || pl.Count < 2)
                    {
                        pl = new List<CutPoint>(2);
                        pl.Add(c.P0);
                        pl.Add(c.P1);
                    }
                    chPl.Add(pl);
                    chBb.Add(AcutGeometry.PointsBbox(pl));
                }
            }
            List<List<CutBBox>> chSegBbs = new List<List<CutBBox>>(chPl.Count);
            for (int k = 0; k < chPl.Count; k++)
            {
                List<CutPoint> plk = chPl[k];
                if (Math.Abs(chBul[k]) >= 1e-12)
                {
                    List<CutBBox> one = new List<CutBBox>(1);
                    one.Add(chBb[k]);
                    chSegBbs.Add(one);
                }
                else
                {
                    List<CutBBox> sbbs = new List<CutBBox>(plk.Count - 1);
                    for (int si = 0; si < plk.Count - 1; si++)
                    {
                        sbbs.Add(new CutBBox(
                            Math.Min(plk[si].X, plk[si + 1].X),
                            Math.Min(plk[si].Y, plk[si + 1].Y),
                            Math.Max(plk[si].X, plk[si + 1].X),
                            Math.Max(plk[si].Y, plk[si + 1].Y)));
                    }
                    chSegBbs.Add(sbbs);
                }
            }

            List<Dictionary<int, List<CutSplitMark>>> chMarks = new List<Dictionary<int, List<CutSplitMark>>>(chPl.Count);
            for (int k = 0; k < chPl.Count; k++)
            {
                chMarks.Add(new Dictionary<int, List<CutSplitMark>>());
            }
            List<CutPoint> xs = new List<CutPoint>();
            List<IndexedDouble> chOrder = new List<IndexedDouble>(chPl.Count);
            for (int i = 0; i < chPl.Count; i++)
            {
                chOrder.Add(new IndexedDouble(i, chBb[i].MinX));
            }
            chOrder.Sort(CompareIndexedDoubleAsc);
            for (int ok = 0; ok < chOrder.Count; ok++)
            {
                int idxK = chOrder[ok].Index;
                CutBBox bbK = chBb[idxK];
                double bbKX2 = bbK.MaxX + 1e-3;
                double bbKY0 = bbK.MinY - 1e-3;
                double bbKY1 = bbK.MaxY + 1e-3;
                for (int oj = ok + 1; oj < chOrder.Count; oj++)
                {
                    int idxJ = chOrder[oj].Index;
                    CutBBox bbJ = chBb[idxJ];
                    if (bbJ.MinX > bbKX2)
                    {
                        break;
                    }
                    if (bbKY0 > bbJ.MaxY || bbJ.MinY > bbKY1)
                    {
                        continue;
                    }
                    int k = idxK < idxJ ? idxK : idxJ;
                    int j = idxK < idxJ ? idxJ : idxK;
                    double bulK = chBul[k];
                    double bulJ = chBul[j];
                    int kSegs = chPl[k].Count - 1;
                    int jSegs = chPl[j].Count - 1;
                    for (int si = 0; si < kSegs; si++)
                    {
                        CutBBox sbk = chSegBbs[k][si];
                        CutPoint a1 = chPl[k][si];
                        CutPoint a2 = chPl[k][si + 1];
                        double bkSeg = Math.Abs(bulK) >= 1e-12 ? bulK : 0.0;
                        for (int sj = 0; sj < jSegs; sj++)
                        {
                            CutBBox sbj = chSegBbs[j][sj];
                            if (sbk.MinX > sbj.MaxX + 1e-3 || sbj.MinX > sbk.MaxX + 1e-3 ||
                                sbk.MinY > sbj.MaxY + 1e-3 || sbj.MinY > sbk.MaxY + 1e-3)
                            {
                                continue;
                            }
                            CutPoint b1 = chPl[j][sj];
                            CutPoint b2 = chPl[j][sj + 1];
                            double bjSeg = Math.Abs(bulJ) >= 1e-12 ? bulJ : 0.0;
                            if (Math.Abs(bkSeg) >= 1e-12 || Math.Abs(bjSeg) >= 1e-12)
                            {
                                List<CutHit> arcHits = AcutGeometry.ArcArcHits(a1, a2, bkSeg, b1, b2, bjSeg, 1e-6);
                                for (int hi = 0; hi < arcHits.Count; hi++)
                                {
                                    double tk = arcHits[hi].T;
                                    double tj = arcHits[hi].U;
                                    int xi = xs.Count;
                                    xs.Add(arcHits[hi].Point);
                                    AddChordMark(chMarks[k], si, kSegs, tk, xi);
                                    AddChordMark(chMarks[j], sj, jSegs, tj, xi);
                                }
                            }
                            else
                            {
                                CutParamHit? tuOpt = OffsetAndPaths.SegCrossTies(a1, a2, b1, b2);
                                if (!tuOpt.HasValue)
                                {
                                    continue;
                                }
                                double tk = tuOpt.Value.T;
                                double tj = tuOpt.Value.U;
                                int xi = xs.Count;
                                xs.Add(new CutPoint(
                                    a1.X + tk * (a2.X - a1.X),
                                    a1.Y + tk * (a2.Y - a1.Y)));
                                AddChordMark(chMarks[k], si, kSegs, tk, xi);
                                AddChordMark(chMarks[j], sj, jSegs, tj, xi);
                            }
                        }
                    }
                }
            }

            List<int> xids = new List<int>(xs.Count);
            for (int i = 0; i < xs.Count; i++)
            {
                xids.Add(nidx.GetOrAdd(xs[i]));
            }
            int nx = xs.Count;
            for (int ci = 0; ci < chords.Count; ci++)
            {
                CutRingChord c = chords[ci];
                int a0 = nidx.GetOrAdd(c.P0);
                int b0 = nidx.GetOrAdd(c.P1);
                if (a0 == b0)
                {
                    continue;
                }
                Dictionary<int, List<CutSplitMark>> mk = new Dictionary<int, List<CutSplitMark>>();
                foreach (KeyValuePair<int, List<CutSplitMark>> kv in chMarks[ci])
                {
                    List<CutSplitMark> mapped = new List<CutSplitMark>(kv.Value.Count);
                    for (int mi = 0; mi < kv.Value.Count; mi++)
                    {
                        CutSplitMark sm = kv.Value[mi];
                        mapped.Add(new CutSplitMark(sm.T, xids[sm.NodeId]));
                    }
                    mk[kv.Key] = mapped;
                }
                double cbul = chBul[ci];
                if (Math.Abs(cbul) >= 1e-12)
                {
                    if (mk.Count == 0)
                    {
                        CutEdge edge = new CutEdge(a0, b0, true);
                        edge.Bulge = cbul;
                        edge.Path = null;
                        edges.Add(edge);
                        continue;
                    }
                    List<CutSplitMark> seg0;
                    List<IndexedRawMark> rawMk = new List<IndexedRawMark>();
                    if (mk.TryGetValue(0, out seg0))
                    {
                        for (int mi = 0; mi < seg0.Count; mi++)
                        {
                            rawMk.Add(new IndexedRawMark(mi, seg0[mi].T, seg0[mi].NodeId));
                        }
                    }
                    rawMk.Sort(CompareIndexedRawMark);
                    List<ChainNode> chain = new List<ChainNode>();
                    chain.Add(new ChainNode(0.0, a0));
                    for (int mi = 0; mi < rawMk.Count; mi++)
                    {
                        double tv = rawMk[mi].T;
                        int nidVal = rawMk[mi].NodeId;
                        if (tv <= 1e-9 || tv >= 1.0 - 1e-9)
                        {
                            continue;
                        }
                        if (Math.Abs(tv - chain[chain.Count - 1].T) <= 1e-9 || nidVal == chain[chain.Count - 1].NodeId)
                        {
                            continue;
                        }
                        chain.Add(new ChainNode(tv, nidVal));
                    }
                    chain.Add(new ChainNode(1.0, b0));
                    for (int idxC = 0; idxC < chain.Count - 1; idxC++)
                    {
                        double ta = chain[idxC].T;
                        int na = chain[idxC].NodeId;
                        double tb = chain[idxC + 1].T;
                        int nb = chain[idxC + 1].NodeId;
                        if (tb - ta <= 1e-9 || na == nb)
                        {
                            continue;
                        }
                        CutEdge edge = new CutEdge(na, nb, true);
                        edge.Bulge = AcutGeometry.ArcSubBulge(cbul, ta, tb);
                        edge.Path = null;
                        edges.Add(edge);
                    }
                    continue;
                }
                if (mk.Count == 0)
                {
                    for (int ei = 0; ei < edges.Count; ei++)
                    {
                        CutEdge e = edges[ei];
                        if (e.Cut && ((e.A == a0 && e.B == b0) || (e.A == b0 && e.B == a0)))
                        {
                            throw new InvalidOperationException("两条切割线的路径重合，暂不支持");
                        }
                    }
                }
                List<CutSplitPart> parts = OffsetAndPaths.SplitPolyline(chPl[ci], mk, a0, b0);
                for (int pi = 0; pi < parts.Count; pi++)
                {
                    CutSplitPart sp = parts[pi];
                    if (sp.NodeA == sp.NodeB)
                    {
                        continue;
                    }
                    CutEdge edge = new CutEdge(sp.NodeA, sp.NodeB, true);
                    edge.Bulge = 0.0;
                    edge.Path = sp.Points;
                    edges.Add(edge);
                }
            }
            if (verbose)
            {
                int cutEdgeCount = 0;
                for (int ei = 0; ei < edges.Count; ei++)
                {
                    if (edges[ei].Cut) cutEdgeCount += 1;
                }
                int crossedChords = 0;
                for (int ci = 0; ci < chMarks.Count; ci++)
                {
                    if (chMarks[ci].Count > 0) crossedChords += 1;
                }
                string crossMsg = nx == 0
                    ? ""
                    : Fmt("，{0} 条切割线交叉，在 {1} 处断开", crossedChords, nx);
                log(Fmt("  节点 {0} | 边 {1}（其中切割边 {2}{3}）", nodes.Count, edges.Count, cutEdgeCount, crossMsg));
            }

            // ---- 面遍历 + 认面 ----
            List<List<CutHalfEdge>> faces = GraphFaces(nodes, edges);
            List<FaceCandidate> polys = new List<FaceCandidate>();
            for (int fi = 0; fi < faces.Count; fi++)
            {
                CutFacePoly fp = FacePoly(faces[fi], edges, nodes);
                if (fp.Points.Count < 2)
                {
                    continue;
                }
                double aa = AcutGeometry.AreaExact(fp.Points, fp.Bulges);
                if (aa <= 1e-9)
                {
                    continue;
                }
                polys.Add(new FaceCandidate(
                    fp.Points, fp.Bulges, fp.CutFlags, aa, AcutGeometry.SignedArea(fp.Points, fp.Bulges)));
            }
            if (polys.Count == 0)
            {
                throw new InvalidOperationException("没有分出面");
            }

            int biMax = 0;
            for (int i = 1; i < polys.Count; i++)
            {
                if (polys[i].Area > polys[biMax].Area)
                {
                    biMax = i;
                }
            }
            double sgn = polys[biMax].Sa > 0.0 ? 1.0 : -1.0;
            List<FaceCandidate> filtered = new List<FaceCandidate>(polys.Count);
            for (int i = 0; i < polys.Count; i++)
            {
                if (i == biMax || polys[i].Sa * sgn <= 0.0)
                {
                    filtered.Add(polys[i]);
                }
            }
            polys = filtered;
            if (polys.Count == 0)
            {
                throw new InvalidOperationException("没有分出面");
            }
            if (verbose)
            {
                List<string> items = new List<string>(polys.Count);
                for (int i = 0; i < polys.Count; i++)
                {
                    items.Add(Fmt("{0:F1}/{1}点", polys[i].Area, polys[i].Pts.Count));
                }
                log("  各面面积：" + string.Join("  ", items.ToArray()));
            }

            int outerI = 0;
            for (int i = 1; i < polys.Count; i++)
            {
                if (polys[i].Area > polys[outerI].Area)
                {
                    outerI = i;
                }
            }
            if (Math.Abs(polys[outerI].Area - aOuter) > Math.Max(1e-6 * aOuter, 1e-6))
            {
                throw new InvalidOperationException(
                    Fmt("未找到外轮廓面（最大面 {0:F3} vs {1:F3}）", polys[outerI].Area, aOuter));
            }

            Dictionary<int, bool> holeI = new Dictionary<int, bool>();
            for (int li = 1; li < loops.Count; li++)
            {
                CutLoop L = loops[li];
                int found = -1;
                double areaTol = Math.Max(1e-6 * Math.Max(1.0, L.Area), 1e-6);
                List<CutPoint> lv = L.V;
                List<double> lb = L.B;
                for (int i = 0; i < polys.Count; i++)
                {
                    if (i == outerI || holeI.ContainsKey(i)) continue;
                    if (Math.Abs(polys[i].Area - L.Area) > areaTol) continue;
                    bool allOn = true;
                    List<CutPoint> ptsP = polys[i].Pts;
                    for (int pi = 0; pi < ptsP.Count; pi++)
                    {
                        if (CurvesAndHits.DistToOutline(ptsP[pi], lv, lb) > 1e-2) { allOn = false; break; }
                    }
                    if (allOn) { found = i; break; }
                }
                if (found < 0)
                {
                    CutBBox lbx = CurvesAndHits.BboxExact(lv, lb);
                    for (int i = 0; i < polys.Count; i++)
                    {
                        if (i == outerI || holeI.ContainsKey(i)) continue;
                        if (Math.Abs(polys[i].Area - L.Area) > areaTol) continue;
                        List<CutPoint> ptsP = polys[i].Pts;
                        if (ptsP.Count == 0) continue;
                        CutBBox pbx = AcutGeometry.PointsBbox(ptsP);
                        if (pbx.MaxX < lbx.MinX - 0.25 || pbx.MinX > lbx.MaxX + 0.25 ||
                            pbx.MaxY < lbx.MinY - 0.25 || pbx.MinY > lbx.MaxY + 0.25) continue;
                        bool allIn = true;
                        for (int pi = 0; pi < ptsP.Count; pi++)
                        {
                            if (CurvesAndHits.DistToOutline(ptsP[pi], lv, lb) > 0.25 &&
                                !CurvesAndHits.InsidePoly(ptsP[pi], lv, lb)) { allIn = false; break; }
                        }
                        if (allIn) { found = i; break; }
                    }
                }
                if (found < 0)
                {
                    throw new InvalidOperationException(Fmt("认不出内圈 {0} 对应的面（面积 {1:F3}）", L.Handle, L.Area));
                }
                holeI[found] = true;
            }

            List<FaceCandidate> rawPieces = new List<FaceCandidate>();
            for (int i = 0; i < polys.Count; i++)
            {
                if (i == outerI || holeI.ContainsKey(i))
                {
                    continue;
                }
                rawPieces.Add(polys[i]);
            }
            if (verbose)
            {
                log(Fmt("  面 {0} 个（外面 1 + 孔洞 {1} + 材料 {2}）", polys.Count, holeI.Count, rawPieces.Count));
            }

            double bounded = 0.0;
            for (int i = 0; i < polys.Count; i++)
            {
                if (i != outerI)
                {
                    bounded += polys[i].Area;
                }
            }
            double sumA = 0.0;
            for (int i = 0; i < rawPieces.Count; i++)
            {
                sumA += AcutGeometry.AreaExact(rawPieces[i].Pts, rawPieces[i].Bl);
            }
            bool areaOk = Math.Abs(bounded - aOuter) <= Math.Max(1e-6 * aOuter, 1e-6) &&
                          Math.Abs(sumA - aNet) <= Math.Max(1e-9 * aNet, 1e-6) &&
                          rawPieces.Count > 0;
            if (verbose)
            {
                log(Fmt("  内部面合计 {0:F3}（应=外圈 {1:F3}）| 材料块 {2} 块 合计 {3:F3}（应=净面积 {4:F3}）{5}",
                    bounded, aOuter, rawPieces.Count, sumA, aNet, areaOk ? "通过" : "不通过"));
            }
            if (!areaOk)
            {
                throw new InvalidOperationException("环形容积校验不通过");
            }

            double d = overMmFn != null ? overMmFn() : 3.0;
            int nbad = 0;
            List<CutPiece> finalPieces = new List<CutPiece>(rawPieces.Count);
            if (Math.Abs(d) >= 1e-9)
            {
                double gsum = 0.0;
                for (int i = 0; i < rawPieces.Count; i++)
                {
                    string nm = Fmt("part{0:D2}", i + 1);
                    CutGrowResult gr = OffsetAndPaths.GrowPiece(rawPieces[i].Pts, rawPieces[i].Bl, rawPieces[i].Cut, d);
                    nbad += gr.BadCount;
                    gsum += AcutGeometry.AreaExact(gr.Points, gr.Bulges);
                    finalPieces.Add(new CutPiece(nm, gr.Points, gr.Bulges));
                }
                if (verbose)
                {
                    string badSuffix = nbad == 0 ? "" : Fmt("｜{0} 个角自动兜底", nbad);
                    log(Fmt("  切边留量 {0:G} mm：面积合计 {1:F3} → {2:F3}（{3:+0.0;-0.0;0.0}%）{4}",
                        d, sumA, gsum, (gsum - sumA) / sumA * 100.0, badSuffix));
                }
            }
            else
            {
                for (int i = 0; i < rawPieces.Count; i++)
                {
                    string nm = Fmt("part{0:D2}", i + 1);
                    finalPieces.Add(new CutPiece(nm, rawPieces[i].Pts, rawPieces[i].Bl));
                }
            }

            CutRingPlanResult result = new CutRingPlanResult();
            result.Handle = hs[0];
            result.Holes = hs.GetRange(1, hs.Count - 1);
            result.Ring = true;
            result.Layer = ents[hs[0]].Layer;
            result.AOrig = aNet;
            result.AOuter = aOuter;
            result.AHole = aHole;
            result.ASum = sumA;
            result.Over = d;
            result.Bad = nbad;
            result.Pieces = finalPieces;
            return result;
        }

        private static void AddChordMark(
            Dictionary<int, List<CutSplitMark>> marks,
            int segIdx,
            int segCount,
            double t,
            int xi)
        {
            if ((t > 1e-7 && t < 1.0 - 1e-7) || (segIdx > 0 && t <= 1e-7) || (segIdx < segCount - 1 && t >= 1.0 - 1e-7))
            {
                List<CutSplitMark> lst;
                if (!marks.TryGetValue(segIdx, out lst))
                {
                    lst = new List<CutSplitMark>();
                    marks[segIdx] = lst;
                }
                lst.Add(new CutSplitMark(t, xi));
            }
        }
    }
}
