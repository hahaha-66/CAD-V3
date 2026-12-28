using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Core.Cut;

namespace PureCS.Tasks
{
    public static partial class Task03Cut
    {
        // V2 Source: src/autocut_planner.py:285-530 (_split_and_build_graph)
        private static bool SplitAndBuildGraph(
            List<CutPoint> V,
            List<double> B,
            int N,
            List<CutChordItem> myTies,
            List<CutChordItem> partialCuts,
            List<CutBBox> edgeBbs,
            List<string> logs,
            out List<CutPoint> nodes,
            out List<CutEdge> edges,
            out int nch,
            out int nx)
        {
            List<List<SegNodeItem>> segsNodes = new List<List<SegNodeItem>>(N);
            for (int i = 0; i < N; i++)
            {
                List<SegNodeItem> list = new List<SegNodeItem>();
                list.Add(new SegNodeItem(0.0, V[i], new List<SegNodeRef>()));
                segsNodes.Add(list);
            }
            List<CutChordItem> allCuts = new List<CutChordItem>(myTies.Count + partialCuts.Count);
            allCuts.AddRange(myTies);
            allCuts.AddRange(partialCuts);
            int mFull = myTies.Count;
            int mAll = allCuts.Count;

            for (int k = 0; k < mAll; k++)
            {
                bool isFull = k < mFull;
                List<int> sides = new List<int>(2);
                if (isFull || allCuts[k].OnBnd0) sides.Add(0);
                if (isFull || allCuts[k].OnBnd1) sides.Add(1);
                for (int si = 0; si < sides.Count; si++)
                {
                    int side = sides[si];
                    CutPoint p = side == 0 ? allCuts[k].P0 : allCuts[k].P1;
                    int bestI = -1;
                    double bestT = 0.0;
                    double bestD = 1e18;
                    for (int s = 0; s < N; s++)
                    {
                        CutBBox eb = edgeBbs[s];
                        if (p.X < eb.MinX - bestD || p.X > eb.MaxX + bestD ||
                            p.Y < eb.MinY - bestD || p.Y > eb.MaxY + bestD)
                        {
                            continue;
                        }
                        CutNearestResult nr = CurvesAndHits.NearestT(p, V[s], V[(s + 1) % N], B[s]);
                        if (nr.Dist < bestD)
                        {
                            bestI = s;
                            bestT = nr.T;
                            bestD = nr.Dist;
                        }
                    }
                    if (bestD > 1.0)
                    {
                        if (isFull)
                        {
                            throw new InvalidOperationException(
                                string.Format(CultureInfo.InvariantCulture, "交点偏离轮廓 {0:F3}mm", bestD));
                        }
                        continue;
                    }
                    if (AcutGeometry.Dist(p, V[(bestI + 1) % N]) <= 1e-4 || bestT > 1.0 - 1e-6)
                    {
                        segsNodes[(bestI + 1) % N][0].Refs.Add(new SegNodeRef(k, side));
                    }
                    else if (AcutGeometry.Dist(p, V[bestI]) <= 1e-4 || bestT < 1e-6)
                    {
                        segsNodes[bestI][0].Refs.Add(new SegNodeRef(k, side));
                    }
                    else
                    {
                        List<SegNodeRef> refs = new List<SegNodeRef>(1);
                        refs.Add(new SegNodeRef(k, side));
                        segsNodes[bestI].Add(new SegNodeItem(bestT, p, refs));
                    }
                }
            }

            List<PolyNodeEntry> G = new List<PolyNodeEntry>();
            Dictionary<CutEdgeKey, int> cutpos = new Dictionary<CutEdgeKey, int>();
            for (int i = 0; i < N; i++)
            {
                CutPoint vStart = V[i];
                CutPoint vEnd = V[(i + 1) % N];
                List<SegNodeItem> sorted = new List<SegNodeItem>();
                for (int r = 1; r < segsNodes[i].Count; r++)
                {
                    sorted.Add(segsNodes[i][r]);
                }
                sorted.Sort(CompareSegNodeByT);
                List<SegNodeItem> mid = new List<SegNodeItem>();
                for (int r = 0; r < sorted.Count; r++)
                {
                    SegNodeItem curItem = sorted[r];
                    if (AcutGeometry.Dist(curItem.Pt, vStart) <= 1e-4)
                    {
                        segsNodes[i][0].Refs.AddRange(curItem.Refs);
                        continue;
                    }
                    if (AcutGeometry.Dist(curItem.Pt, vEnd) <= 1e-4)
                    {
                        segsNodes[(i + 1) % N][0].Refs.AddRange(curItem.Refs);
                        continue;
                    }
                    if (mid.Count > 0 && AcutGeometry.Dist(curItem.Pt, mid[mid.Count - 1].Pt) <= 1e-4)
                    {
                        mid[mid.Count - 1].Refs.AddRange(curItem.Refs);
                    }
                    else
                    {
                        mid.Add(new SegNodeItem(curItem.T, curItem.Pt, new List<SegNodeRef>(curItem.Refs)));
                    }
                }
                List<SegNodeItem> entList = new List<SegNodeItem>(mid.Count + 2);
                entList.Add(segsNodes[i][0]);
                entList.AddRange(mid);
                entList.Add(new SegNodeItem(1.0, vEnd, new List<SegNodeRef>()));
                for (int j = 0; j < entList.Count - 1; j++)
                {
                    double ta = entList[j].T;
                    double tb = entList[j + 1].T;
                    int idx = G.Count;
                    G.Add(new PolyNodeEntry(entList[j].Pt, CurvesAndHits.BulgeFrac(B[i], tb - ta)));
                    List<SegNodeRef> refs = entList[j].Refs;
                    for (int ri = 0; ri < refs.Count; ri++)
                    {
                        CutEdgeKey key = new CutEdgeKey(refs[ri].CutIndex, refs[ri].Side);
                        if (cutpos.ContainsKey(key))
                        {
                            throw new InvalidOperationException("重复的切割端点");
                        }
                        cutpos[key] = idx;
                    }
                }
            }
            int K = G.Count;
            for (int k = 0; k < mFull; k++)
            {
                int u;
                int v;
                if (!cutpos.TryGetValue(new CutEdgeKey(k, 0), out u) ||
                    !cutpos.TryGetValue(new CutEdgeKey(k, 1), out v))
                {
                    throw new InvalidOperationException("切割 " + k.ToString() + " 端点缺失");
                }
                if (u == v)
                {
                    throw new InvalidOperationException("切割 " + k.ToString() + " 两端同点");
                }
            }

            List<List<CutPoint>> tiePl = new List<List<CutPoint>>(mAll);
            List<double> tieBul = new List<double>(mAll);
            List<CutBBox> tieBb = new List<CutBBox>(mAll);
            for (int k = 0; k < mAll; k++)
            {
                CutChordItem t = allCuts[k];
                tieBul.Add(t.Bulge);
                if (Math.Abs(t.Bulge) >= 1e-12)
                {
                    List<CutPoint> pl = new List<CutPoint>(2);
                    pl.Add(t.P0);
                    pl.Add(t.P1);
                    tiePl.Add(pl);
                    tieBb.Add(AcutGeometry.SegBboxExact(t.P0, t.P1, t.Bulge));
                }
                else
                {
                    List<CutPoint> pl = t.Path;
                    if (pl == null || pl.Count < 2)
                    {
                        pl = new List<CutPoint>(2);
                        pl.Add(t.P0);
                        pl.Add(t.P1);
                    }
                    tiePl.Add(pl);
                    tieBb.Add(AcutGeometry.PointsBbox(pl));
                }
            }

            List<CutPoint> initNodes = new List<CutPoint>(K);
            for (int i = 0; i < K; i++)
            {
                initNodes.Add(G[i].Pt);
            }
            CutNodeIndex nidx = new CutNodeIndex(initNodes, 1e-4, 1e-3);
            nodes = nidx.Nodes;
            for (int k = mFull; k < mAll; k++)
            {
                CutEdgeKey k0 = new CutEdgeKey(k, 0);
                CutEdgeKey k1 = new CutEdgeKey(k, 1);
                if (!cutpos.ContainsKey(k0)) cutpos[k0] = nidx.GetOrAdd(allCuts[k].P0);
                if (!cutpos.ContainsKey(k1)) cutpos[k1] = nidx.GetOrAdd(allCuts[k].P1);
            }

            List<List<CutBBox>> tieSegBbs = new List<List<CutBBox>>(mAll);
            for (int k = 0; k < mAll; k++)
            {
                List<CutPoint> plk = tiePl[k];
                if (Math.Abs(tieBul[k]) >= 1e-12)
                {
                    List<CutBBox> one = new List<CutBBox>(1);
                    one.Add(AcutGeometry.SegBboxExact(plk[0], plk[1], tieBul[k]));
                    tieSegBbs.Add(one);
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
                    tieSegBbs.Add(sbbs);
                }
            }

            List<Dictionary<int, List<CutSplitMark>>> marksAll = new List<Dictionary<int, List<CutSplitMark>>>(mAll);
            List<IndexedBBoxX> order = new List<IndexedBBoxX>(mAll);
            for (int k = 0; k < mAll; k++)
            {
                marksAll.Add(new Dictionary<int, List<CutSplitMark>>());
                order.Add(new IndexedBBoxX(k, tieBb[k].MinX));
            }
            order.Sort(CompareIndexedBBoxX);

            for (int ok = 0; ok < mAll; ok++)
            {
                int idxK = order[ok].Index;
                CutBBox bbK = tieBb[idxK];
                double x2K = bbK.MaxX + 1e-3;
                double y0K = bbK.MinY - 1e-3;
                double y1K = bbK.MaxY + 1e-3;
                for (int oj = ok + 1; oj < mAll; oj++)
                {
                    int idxJ = order[oj].Index;
                    CutBBox bbJ = tieBb[idxJ];
                    if (bbJ.MinX > x2K) break;
                    if (y0K > bbJ.MaxY || bbJ.MinY > y1K) continue;
                    int k = idxK < idxJ ? idxK : idxJ;
                    int j = idxK < idxJ ? idxJ : idxK;
                    double bulK = tieBul[k];
                    double bulJ = tieBul[j];
                    int kSegs = tiePl[k].Count - 1;
                    int jSegs = tiePl[j].Count - 1;
                    for (int si = 0; si < kSegs; si++)
                    {
                        CutBBox sbk = tieSegBbs[k][si];
                        CutPoint a1 = tiePl[k][si];
                        CutPoint a2 = tiePl[k][si + 1];
                        double bkSeg = Math.Abs(bulK) >= 1e-12 ? bulK : 0.0;
                        for (int sj = 0; sj < jSegs; sj++)
                        {
                            CutBBox sbj = tieSegBbs[j][sj];
                            if (sbk.MinX > sbj.MaxX + 1e-3 || sbj.MinX > sbk.MaxX + 1e-3 ||
                                sbk.MinY > sbj.MaxY + 1e-3 || sbj.MinY > sbk.MaxY + 1e-3)
                            {
                                continue;
                            }
                            CutPoint b1 = tiePl[j][sj];
                            CutPoint b2 = tiePl[j][sj + 1];
                            double bjSeg = Math.Abs(bulJ) >= 1e-12 ? bulJ : 0.0;
                            if (Math.Abs(bkSeg) >= 1e-12 || Math.Abs(bjSeg) >= 1e-12)
                            {
                                List<CutHit> arcHits = AcutGeometry.ArcArcHits(a1, a2, bkSeg, b1, b2, bjSeg, 1e-6);
                                for (int hi = 0; hi < arcHits.Count; hi++)
                                {
                                    int xid = nidx.GetOrAdd(arcHits[hi].Point);
                                    AddSplitMarkIfInterior(marksAll[k], si, kSegs, arcHits[hi].T, xid);
                                    AddSplitMarkIfInterior(marksAll[j], sj, jSegs, arcHits[hi].U, xid);
                                }
                            }
                            else
                            {
                                CutParamHit? tu = OffsetAndPaths.SegCrossTiesInclusive(a1, a2, b1, b2, 1e-4);
                                if (!tu.HasValue)
                                {
                                    continue;
                                }
                                double tk = tu.Value.T;
                                double tj = tu.Value.U;
                                CutPoint pt = new CutPoint(a1.X + tk * (a2.X - a1.X), a1.Y + tk * (a2.Y - a1.Y));
                                int xid = nidx.GetOrAdd(pt);
                                AddSplitMarkIfInterior(marksAll[k], si, kSegs, tk, xid);
                                AddSplitMarkIfInterior(marksAll[j], sj, jSegs, tj, xid);
                            }
                        }
                    }
                }
            }
            nx = nidx.Added;

            edges = new List<CutEdge>();
            for (int i = 0; i < K; i++)
            {
                CutEdge e = new CutEdge(i, (i + 1) % K, false);
                e.Bulge = G[i].Bulge;
                edges.Add(e);
            }
            int nxTie = 0;
            for (int k = 0; k < mAll; k++)
            {
                int u = cutpos[new CutEdgeKey(k, 0)];
                int v = cutpos[new CutEdgeKey(k, 1)];
                if (marksAll[k].Count > 0) nxTie++;
                double tbul = tieBul[k];
                if (Math.Abs(tbul) >= 1e-12)
                {
                    if (marksAll[k].Count == 0)
                    {
                        if (u != v)
                        {
                            CutEdge e = new CutEdge(u, v, true);
                            e.Bulge = tbul;
                            edges.Add(e);
                        }
                        continue;
                    }
                    List<CutSplitMark> rawList;
                    List<IndexedArcMark> rawMk = new List<IndexedArcMark>();
                    if (marksAll[k].TryGetValue(0, out rawList))
                    {
                        for (int mi = 0; mi < rawList.Count; mi++)
                        {
                            rawMk.Add(new IndexedArcMark(mi, rawList[mi].T, rawList[mi].NodeId));
                        }
                    }
                    rawMk.Sort(CompareIndexedArcMark);
                    List<double> chainT = new List<double>();
                    List<int> chainN = new List<int>();
                    chainT.Add(0.0);
                    chainN.Add(u);
                    for (int mi = 0; mi < rawMk.Count; mi++)
                    {
                        double tv = rawMk[mi].T;
                        int nid = rawMk[mi].NodeId;
                        if (tv <= 1e-9 || tv >= 1.0 - 1e-9) continue;
                        if (Math.Abs(tv - chainT[chainT.Count - 1]) <= 1e-9 || nid == chainN[chainN.Count - 1]) continue;
                        chainT.Add(tv);
                        chainN.Add(nid);
                    }
                    chainT.Add(1.0);
                    chainN.Add(v);
                    for (int ic = 0; ic < chainT.Count - 1; ic++)
                    {
                        if (chainT[ic + 1] - chainT[ic] <= 1e-9 || chainN[ic] == chainN[ic + 1]) continue;
                        CutEdge e = new CutEdge(chainN[ic], chainN[ic + 1], true);
                        e.Bulge = AcutGeometry.ArcSubBulge(tbul, chainT[ic], chainT[ic + 1]);
                        edges.Add(e);
                    }
                    continue;
                }
                List<CutSplitPart> parts = OffsetAndPaths.SplitPolyline(tiePl[k], marksAll[k], u, v);
                for (int pi = 0; pi < parts.Count; pi++)
                {
                    if (parts[pi].NodeA == parts[pi].NodeB) continue;
                    CutEdge e = new CutEdge(parts[pi].NodeA, parts[pi].NodeB, true);
                    e.Bulge = 0.0;
                    e.Path = parts[pi].Points;
                    edges.Add(e);
                }
            }
            edges = OffsetAndPaths.PruneDangleEdges(edges, K);
            nch = 0;
            for (int i = 0; i < edges.Count; i++)
            {
                if (edges[i].Cut) nch++;
            }
            if (nch == 0)
            {
                return false;
            }
            AddLog(
                logs,
                "  节点 " + nodes.Count.ToString() + " | 弦 " + nch.ToString() +
                (nx == 0 ? "" : "（" + nxTie.ToString() + " 条切割线相互交叉，在 " + nx.ToString() + " 个交点处断开）"));
            return true;
        }

        // V2 Source: src/autocut_planner.py:533-582 (_extract_faces_and_pieces)
        private static List<FacePieceItem> ExtractFacesAndPieces(
            List<CutPoint> nodes,
            List<CutEdge> edges,
            double aOrig,
            List<CutPoint> V,
            List<double> B,
            int nch,
            int nx,
            List<string> logs,
            out double sumA)
        {
            List<List<CutHalfEdge>> faces = FacesAndPlanning.GraphFaces(nodes, edges);
            int wantF = OffsetAndPaths.EulerExpectedFaces(nodes, edges);
            AddLog(logs, "  平面图面数 " + faces.Count.ToString() + "（应为 " + wantF.ToString() + "）");

            List<FacePieceItem> facePolys = new List<FacePieceItem>();
            for (int fi = 0; fi < faces.Count; fi++)
            {
                CutFacePoly fp = FacesAndPlanning.FacePoly(faces[fi], edges, nodes);
                if (fp.Points.Count < 2) continue;
                double aa = AcutGeometry.AreaExact(fp.Points, fp.Bulges);
                if (aa < 1e-9) continue;
                facePolys.Add(new FacePieceItem("", fp.Points, fp.Bulges, fp.CutFlags, aa));
            }
            if (facePolys.Count == 0)
            {
                throw new InvalidOperationException("面遍历没有产出任何面");
            }
            int outer = 0;
            for (int i = 1; i < facePolys.Count; i++)
            {
                if (facePolys[i].Area > facePolys[outer].Area)
                {
                    outer = i;
                }
            }
            if (Math.Abs(facePolys[outer].Area - aOrig) / aOrig > 1e-6)
            {
                int nc = OffsetAndPaths.OutlineCrossings(V, B);
                throw new InvalidOperationException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "未找到外轮廓面（最大面 {0:F3} vs {1:F3}｜弦 {2}、交叉 {3}、面 {4}{5}）",
                        facePolys[outer].Area,
                        aOrig,
                        nch,
                        nx,
                        facePolys.Count,
                        nc == 0 ? "" : "；轮廓自交 " + nc.ToString() + " 处"));
            }

            List<FacePieceItem> pieces = new List<FacePieceItem>();
            for (int i = 0; i < facePolys.Count; i++)
            {
                if (i == outer) continue;
                FacePieceItem item = facePolys[i];
                item.Name = string.Format(CultureInfo.InvariantCulture, "part{0:D2}", pieces.Count + 1);
                pieces.Add(item);
            }
            pieces.Sort(CompareFacePieceDesc);

            sumA = 0.0;
            for (int i = 0; i < pieces.Count; i++)
            {
                sumA += AcutGeometry.AreaExact(pieces[i].Pts, pieces[i].Bul);
            }
            double dev = (sumA - aOrig) / aOrig;
            bool ok = (pieces.Count == wantF - 1) && Math.Abs(sumA - aOrig) <= Math.Max(1e-9 * aOrig, 1e-6);
            AddLog(
                logs,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "  块数 {0}（应 {1}）| 面积合计 {2:F3} | 原始 {3:F3} | 偏差 {4:0.00E+00} {5}",
                    pieces.Count,
                    wantF - 1,
                    sumA,
                    aOrig,
                    dev,
                    ok ? "通过" : "不通过"));
            if (!ok)
            {
                throw new InvalidOperationException("规划数值校验不通过");
            }
            return pieces;
        }

        // V2 Source: src/autocut_planner.py:585-605 (_offset_pieces)
        private static List<CutPiece> OffsetPieces(
            List<FacePieceItem> rawPieces,
            double sumA,
            double overMm,
            List<string> logs,
            out int nbad)
        {
            nbad = 0;
            List<CutPiece> result = new List<CutPiece>(rawPieces.Count);
            if (Math.Abs(overMm) >= 1e-9)
            {
                double gsum = 0.0;
                for (int i = 0; i < rawPieces.Count; i++)
                {
                    FacePieceItem fp = rawPieces[i];
                    CutGrowResult gr = OffsetAndPaths.GrowPiece(fp.Pts, fp.Bul, fp.Cut, overMm);
                    nbad += gr.BadCount;
                    gsum += AcutGeometry.AreaExact(gr.Points, gr.Bulges);
                    result.Add(new CutPiece(fp.Name, gr.Points, gr.Bulges));
                }
                string action = overMm > 0.0 ? "外推" : "内缩";
                AddLog(
                    logs,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "  切边留量 {0:G} mm：每块贴切割线的边{1} {2:G} mm，面积合计 {3:F3} → {4:F3}（{5:+0.0;-0.0;0.0}%）{6}",
                        overMm,
                        action,
                        Math.Abs(overMm),
                        sumA,
                        gsum,
                        sumA > 1e-12 ? (gsum - sumA) / sumA * 100.0 : 0.0,
                        nbad == 0 ? "" : "｜" + nbad.ToString() + " 个角自动兜底"));
            }
            else
            {
                for (int i = 0; i < rawPieces.Count; i++)
                {
                    FacePieceItem fp = rawPieces[i];
                    result.Add(new CutPiece(fp.Name, fp.Pts, fp.Bul));
                }
            }
            return result;
        }

        // V2 Source: src/autocut_planner.py:442-462 (interior split mark helper)
        private static void AddSplitMarkIfInterior(
            Dictionary<int, List<CutSplitMark>> marks,
            int segIdx,
            int segCount,
            double t,
            int nodeId)
        {
            if ((t > 1e-7 && t < 1.0 - 1e-7) ||
                (segIdx > 0 && t <= 1e-7) ||
                (segIdx < segCount - 1 && t >= 1.0 - 1e-7))
            {
                List<CutSplitMark> lst;
                if (!marks.TryGetValue(segIdx, out lst))
                {
                    lst = new List<CutSplitMark>();
                    marks[segIdx] = lst;
                }
                lst.Add(new CutSplitMark(t, nodeId));
            }
        }

        // V2 Source: src/autocut_planner.py:345 (segment node sort)
        private static int CompareSegNodeByT(SegNodeItem a, SegNodeItem b)
        {
            return a.T.CompareTo(b.T);
        }

        // V2 Source: src/autocut_planner.py:415 (sweep-line sort)
        private static int CompareIndexedBBoxX(IndexedBBoxX a, IndexedBBoxX b)
        {
            int c = a.MinX.CompareTo(b.MinX);
            return c != 0 ? c : a.Index.CompareTo(b.Index);
        }

        // V2 Source: src/autocut_planner.py:495 (arc mark sort)
        private static int CompareIndexedArcMark(IndexedArcMark a, IndexedArcMark b)
        {
            int c = a.T.CompareTo(b.T);
            return c != 0 ? c : a.Index.CompareTo(b.Index);
        }

        // V2 Source: src/autocut_planner.py:567 (piece area sort)
        private static int CompareFacePieceDesc(FacePieceItem a, FacePieceItem b)
        {
            return b.Area.CompareTo(a.Area);
        }

        // V2 Source: src/core/cut/faces_and_planning.py:62-66 (origin shift helper)
        private static double MaxAbsCutBBox(CutBBox bb)
        {
            double m = Math.Abs(bb.MinX);
            if (Math.Abs(bb.MinY) > m) m = Math.Abs(bb.MinY);
            if (Math.Abs(bb.MaxX) > m) m = Math.Abs(bb.MaxX);
            if (Math.Abs(bb.MaxY) > m) m = Math.Abs(bb.MaxY);
            return m;
        }

        // V2 Source: src/core/cut/faces_and_planning.py:68-72 (origin shift points helper)
        private static List<CutPoint> ShiftCutPoints(IList<CutPoint> pts, double ox, double oy)
        {
            List<CutPoint> res = new List<CutPoint>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                res.Add(new CutPoint(pts[i].X - ox, pts[i].Y - oy));
            }
            return res;
        }
    }
}
