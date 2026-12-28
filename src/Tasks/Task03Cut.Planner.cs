using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Core.Cut;

namespace PureCS.Tasks
{
    public static partial class Task03Cut
    {
        private sealed class SegNodeRef
        {
            public int CutIndex;
            public int Side;

            public SegNodeRef(int cutIndex, int side)
            {
                CutIndex = cutIndex;
                Side = side;
            }
        }

        private sealed class SegNodeItem
        {
            public double T;
            public CutPoint Pt;
            public List<SegNodeRef> Refs;

            public SegNodeItem(double t, CutPoint pt, List<SegNodeRef> refs)
            {
                T = t;
                Pt = pt;
                Refs = refs;
            }
        }

        private sealed class PolyNodeEntry
        {
            public CutPoint Pt;
            public double Bulge;

            public PolyNodeEntry(CutPoint pt, double bulge)
            {
                Pt = pt;
                Bulge = bulge;
            }
        }

        private struct CutEdgeKey : IEquatable<CutEdgeKey>
        {
            public int CutIndex;
            public int Side;

            public CutEdgeKey(int cutIndex, int side)
            {
                CutIndex = cutIndex;
                Side = side;
            }

            public bool Equals(CutEdgeKey other)
            {
                return CutIndex == other.CutIndex && Side == other.Side;
            }

            public override bool Equals(object obj)
            {
                if (obj is CutEdgeKey)
                {
                    return Equals((CutEdgeKey)obj);
                }
                return false;
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (CutIndex * 397) ^ Side;
                }
            }
        }

        private struct IndexedBBoxX
        {
            public int Index;
            public double MinX;

            public IndexedBBoxX(int index, double minX)
            {
                Index = index;
                MinX = minX;
            }
        }

        private struct IndexedArcMark
        {
            public int Index;
            public double T;
            public int NodeId;

            public IndexedArcMark(int index, double t, int nodeId)
            {
                Index = index;
                T = t;
                NodeId = nodeId;
            }
        }

        private sealed class FacePieceItem
        {
            public string Name;
            public List<CutPoint> Pts;
            public List<double> Bul;
            public List<bool> Cut;
            public double Area;

            public FacePieceItem(string name, List<CutPoint> pts, List<double> bul, List<bool> cut, double area)
            {
                Name = name;
                Pts = pts;
                Bul = bul;
                Cut = cut;
                Area = area;
            }
        }

        // V2 Source: src/core/cut/faces_and_planning.py:57-78 + src/autocut_planner.py:13-43 (plan + _plan_local)
        private static CutShapePlan PlanSingleShape(
            string handle,
            IDictionary<string, CutEntity> ents,
            IList<CutTie> ties,
            CutTieGrid tieGrid,
            CutPlanConfig cfg,
            double overMm,
            List<string> logs)
        {
            CutEntity band;
            if (ents == null || !ents.TryGetValue(handle, out band) || band == null)
            {
                throw new InvalidOperationException("找不到对象 " + handle);
            }
            if (!band.Closed)
            {
                throw new InvalidOperationException("不是闭合多段线");
            }
            CutBBox rawBb = CurvesAndHits.BboxExact(band.Points, band.Bulges);
            double maxAbs = MaxAbsCutBBox(rawBb);
            if (maxAbs > CurvesAndHits.ORIGIN_SHIFT_THRESHOLD)
            {
                double ox = 0.5 * (rawBb.MinX + rawBb.MaxX);
                double oy = 0.5 * (rawBb.MinY + rawBb.MaxY);
                double margin = cfg.BboxMargin + CurvesAndHits.TIE_EXTEND_MM;
                List<CutTie> nearTies = OffsetAndPaths.QueryTieGrid(ties, tieGrid, rawBb, margin);
                CutEntity localBand = band.Clone();
                localBand.Points = ShiftCutPoints(band.Points, ox, oy);
                Dictionary<string, CutEntity> localEnts = new Dictionary<string, CutEntity>();
                localEnts[handle] = localBand;
                List<CutTie> localTies = OffsetAndPaths.ShiftTiesLocal(nearTies, ox, oy);
                CutShapePlan localPlan = PlanLocalCore(handle, localEnts, localTies, null, cfg, overMm, logs);
                if (localPlan == null)
                {
                    return null;
                }
                CutPlanResult wrapper = new CutPlanResult();
                wrapper.Pieces = localPlan.Pieces;
                OffsetAndPaths.ShiftPlanResult(wrapper, ox, oy);
                localPlan.Pieces = wrapper.Pieces;
                return localPlan;
            }
            return PlanLocalCore(handle, ents, ties, tieGrid, cfg, overMm, logs);
        }

        // V2 Source: src/autocut_planner.py:13-43 (_plan_local)
        private static CutShapePlan PlanLocalCore(
            string handle,
            IDictionary<string, CutEntity> ents,
            IList<CutTie> ties,
            CutTieGrid tieGrid,
            CutPlanConfig cfg,
            double overMm,
            List<string> logs)
        {
            CutEntity band;
            if (ents == null || !ents.TryGetValue(handle, out band) || band == null)
            {
                throw new InvalidOperationException("找不到对象 " + handle);
            }
            if (!band.Closed)
            {
                throw new InvalidOperationException("不是闭合多段线");
            }
            CutSanitizeResult san = OffsetAndPaths.SanitizeClosedContour(band.Points, band.Bulges);
            List<CutPoint> V = san.Points;
            List<double> B = san.Bulges;
            int N = V.Count;
            double aOrig = AcutGeometry.AreaExact(V, B);
            if (aOrig <= AcutGeometry.CLOSED_AREA_TOL)
            {
                throw new InvalidOperationException("轮廓面积为 0（可能自交或退化），无法切割");
            }
            string cleanNote = san.RemovedCount > 0
                ? "（已清洗 " + san.RemovedCount.ToString() + " 个重复/微刺顶点）"
                : "";
            AddLog(
                logs,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "  {0} | 顶点 {1}{2} | 面积 {3:F3} | 图层 {4}",
                    handle,
                    N,
                    cleanNote,
                    aOrig,
                    band.Layer ?? ""));

            List<CutChordItem> myTies;
            List<CutChordItem> partialCuts;
            List<CutBBox> edgeBbs;
            if (!CollectCutChords(V, B, N, ties, tieGrid, cfg, logs, out myTies, out partialCuts, out edgeBbs))
            {
                return null;
            }

            List<CutPoint> nodes;
            List<CutEdge> edges;
            int nch;
            int nx;
            if (!SplitAndBuildGraph(V, B, N, myTies, partialCuts, edgeBbs, logs, out nodes, out edges, out nch, out nx))
            {
                return null;
            }

            double sumA;
            List<FacePieceItem> rawPieces = ExtractFacesAndPieces(nodes, edges, aOrig, V, B, nch, nx, logs, out sumA);
            int nbad;
            List<CutPiece> pieces = OffsetPieces(rawPieces, sumA, overMm, logs, out nbad);

            CutShapePlan result = new CutShapePlan();
            result.Handle = handle;
            result.Layer = band.Layer ?? "";
            result.AOrig = aOrig;
            result.AOuter = aOrig;
            result.AHole = 0.0;
            result.ASum = sumA;
            result.OverMm = overMm;
            result.Bad = nbad;
            result.Pieces = pieces;
            return result;
        }

        // V2 Source: src/autocut_planner.py:46-282 (_collect_cut_chords)
        private static bool CollectCutChords(
            List<CutPoint> V,
            List<double> B,
            int N,
            IList<CutTie> ties,
            CutTieGrid tieGrid,
            CutPlanConfig cfg,
            List<string> logs,
            out List<CutChordItem> myTies,
            out List<CutChordItem> partialCuts,
            out List<CutBBox> edgeBbs)
        {
            CutBBox bb = CurvesAndHits.BboxExact(V, B);
            edgeBbs = new List<CutBBox>(N);
            for (int si = 0; si < N; si++)
            {
                edgeBbs.Add(AcutGeometry.SegBboxExact(V[si], V[(si + 1) % N], B[si]));
            }
            double m = cfg.BboxMargin + CurvesAndHits.TIE_EXTEND_MM;

            myTies = new List<CutChordItem>();
            partialCuts = new List<CutChordItem>();
            int nVertex = 0;
            int nOnEdge = 0;
            int nNear = 0;
            int nPath = 0;
            List<CutTie> candTies = OffsetAndPaths.QueryTieGrid(ties, tieGrid, bb, m);

            for (int ti = 0; ti < candTies.Count; ti++)
            {
                CutTie t = candTies[ti];
                CutPoint tp = t.P0;
                CutPoint tq = t.P1;
                CutBBox tbb = t.HasBb ? t.Bb : OffsetAndPaths.TieBbox(t);
                List<CutPoint> tpath = t.Path;
                double tbulge = t.IsTupleStyle ? 0.0 : t.Bulge;
                if (tbb.MinX > bb.MaxX + m || tbb.MaxX < bb.MinX - m ||
                    tbb.MinY > bb.MaxY + m || tbb.MaxY < bb.MinY - m)
                {
                    continue;
                }
                nNear++;
                List<CutChordItem> chords = new List<CutChordItem>();

                if (Math.Abs(tbulge) >= 1e-12 && (tpath == null || tpath.Count <= 2))
                {
                    CutPoint useP0 = tp;
                    CutPoint useP1 = tq;
                    double useBul = tbulge;
                    List<double> dedTs = ArcEdgeHits(useP0, useP1, useBul, V, B, N, edgeBbs);
                    if (dedTs.Count < 2)
                    {
                        CutPoint mid0 = AcutGeometry.ArcPointAt(tp, tq, tbulge, 0.5);
                        if (CurvesAndHits.InsidePoly(mid0, V, B) &&
                            CurvesAndHits.DistToOutline(mid0, V, B) >= 0.5)
                        {
                            CutArcParams ap = AcutGeometry.ArcParams(tp, tq, tbulge);
                            if (ap != null && ap.Radius > 1e-6)
                            {
                                double dAng = Math.Min(Math.Abs(ap.Sweep) * 0.5, CurvesAndHits.TIE_EXTEND_MM / ap.Radius);
                                if (Math.Abs(ap.Sweep) + 2.0 * dAng < 2.0 * Math.PI - 1e-3)
                                {
                                    double sgn = ap.Sweep > 0.0 ? 1.0 : -1.0;
                                    CutPoint ep0 = new CutPoint(
                                        ap.Center.X + ap.Radius * Math.Cos(ap.StartAngle - sgn * dAng),
                                        ap.Center.Y + ap.Radius * Math.Sin(ap.StartAngle - sgn * dAng));
                                    CutPoint ep1 = new CutPoint(
                                        ap.Center.X + ap.Radius * Math.Cos(ap.StartAngle + ap.Sweep + sgn * dAng),
                                        ap.Center.Y + ap.Radius * Math.Sin(ap.StartAngle + ap.Sweep + sgn * dAng));
                                    double ebul = Math.Tan((ap.Sweep + 2.0 * sgn * dAng) * 0.25);
                                    List<double> ehits = ArcEdgeHits(ep0, ep1, ebul, V, B, N, edgeBbs);
                                    if (ehits.Count > 0)
                                    {
                                        useP0 = ep0;
                                        useP1 = ep1;
                                        useBul = ebul;
                                        dedTs = ehits;
                                    }
                                }
                            }
                        }
                    }
                    if (dedTs.Count >= 2)
                    {
                        for (int k = 0; k < dedTs.Count - 1; k++)
                        {
                            double ta0 = dedTs[k];
                            double ta1 = dedTs[k + 1];
                            if (ta1 - ta0 < 1e-7)
                            {
                                continue;
                            }
                            CutPoint p0 = AcutGeometry.ArcPointAt(useP0, useP1, useBul, ta0);
                            CutPoint p1 = AcutGeometry.ArcPointAt(useP0, useP1, useBul, ta1);
                            CutPoint mid = AcutGeometry.ArcPointAt(useP0, useP1, useBul, 0.5 * (ta0 + ta1));
                            if (!CurvesAndHits.InsidePoly(mid, V, B) ||
                                CurvesAndHits.DistToOutline(mid, V, B) < 0.5)
                            {
                                nOnEdge++;
                                continue;
                            }
                            CutChordItem ch = new CutChordItem();
                            ch.P0 = p0;
                            ch.P1 = p1;
                            ch.Bulge = CurvesAndHits.BulgeFrac(useBul, ta1 - ta0);
                            chords.Add(ch);
                        }
                    }
                    else if (dedTs.Count == 1)
                    {
                        double ta0 = dedTs[0];
                        double[] subA = new double[] { 0.0, ta0 };
                        double[] subB = new double[] { ta0, 1.0 };
                        bool[] b0 = new bool[] { false, true };
                        bool[] b1 = new bool[] { true, false };
                        for (int s = 0; s < 2; s++)
                        {
                            if (subB[s] - subA[s] < 1e-7)
                            {
                                continue;
                            }
                            CutPoint sp0 = AcutGeometry.ArcPointAt(useP0, useP1, useBul, subA[s]);
                            CutPoint sp1 = AcutGeometry.ArcPointAt(useP0, useP1, useBul, subB[s]);
                            double sbul = CurvesAndHits.BulgeFrac(useBul, subB[s] - subA[s]);
                            if (AcutGeometry.Dist(sp0, sp1) < 1.0 && Math.Abs(sbul) < 0.1)
                            {
                                continue;
                            }
                            CutPoint mid = AcutGeometry.ArcPointAt(useP0, useP1, useBul, 0.5 * (subA[s] + subB[s]));
                            if (CurvesAndHits.InsidePoly(mid, V, B) &&
                                CurvesAndHits.DistToOutline(mid, V, B) >= 0.5)
                            {
                                CutChordItem pc = new CutChordItem();
                                pc.P0 = sp0;
                                pc.P1 = sp1;
                                pc.Bulge = sbul;
                                pc.OnBnd0 = b0[s];
                                pc.OnBnd1 = b1[s];
                                partialCuts.Add(pc);
                            }
                        }
                    }
                    else
                    {
                        CutPoint mid = AcutGeometry.ArcPointAt(tp, tq, tbulge, 0.5);
                        if (AcutGeometry.Dist(tp, tq) >= 1.0 &&
                            CurvesAndHits.InsidePoly(mid, V, B) &&
                            CurvesAndHits.DistToOutline(mid, V, B) >= 0.5 &&
                            CurvesAndHits.InsidePoly(tp, V, B) &&
                            CurvesAndHits.InsidePoly(tq, V, B))
                        {
                            CutChordItem pc = new CutChordItem();
                            pc.P0 = tp;
                            pc.P1 = tq;
                            pc.Bulge = tbulge;
                            partialCuts.Add(pc);
                        }
                    }
                }
                else if (tpath != null && tpath.Count >= 2)
                {
                    nPath++;
                    List<CutPoint> usePath = tpath;
                    List<CutChainHit> hits = CurvesAndHits.ChainHits(usePath, V, B);
                    if (hits.Count < 2)
                    {
                        double totL = PolylineLen(tpath);
                        CutPoint mid0 = totL > 1e-6 ? OffsetAndPaths.PathAt(tpath, totL * 0.5) : tpath[0];
                        if (CurvesAndHits.InsidePoly(mid0, V, B) &&
                            CurvesAndHits.DistToOutline(mid0, V, B) >= 0.5)
                        {
                            List<CutPoint> extPath = OffsetAndPaths.ExtendPathEnds(tpath, CurvesAndHits.TIE_EXTEND_MM);
                            List<CutChainHit> extHits = CurvesAndHits.ChainHits(extPath, V, B);
                            if (extHits.Count >= 1)
                            {
                                usePath = extPath;
                                hits = extHits;
                            }
                        }
                    }
                    if (hits.Count >= 2)
                    {
                        for (int k = 0; k < hits.Count - 1; k++)
                        {
                            double s0 = hits[k].S;
                            double s1 = hits[k + 1].S;
                            CutPoint p0 = hits[k].Point;
                            CutPoint p1 = hits[k + 1].Point;
                            if (s1 - s0 < 1e-9 || AcutGeometry.Dist(p0, p1) < 1e-9)
                            {
                                continue;
                            }
                            CutPoint mid = OffsetAndPaths.PathAt(usePath, 0.5 * (s0 + s1));
                            if (!CurvesAndHits.InsidePoly(mid, V, B) ||
                                CurvesAndHits.DistToOutline(mid, V, B) < 0.5)
                            {
                                nOnEdge++;
                                continue;
                            }
                            CutChordItem ch = new CutChordItem();
                            ch.P0 = p0;
                            ch.P1 = p1;
                            ch.Path = OffsetAndPaths.PathSlice(usePath, s0, s1);
                            chords.Add(ch);
                        }
                    }
                    else if (hits.Count == 1)
                    {
                        double totL = PolylineLen(usePath);
                        double s0 = hits[0].S;
                        double[] segA = new double[] { 0.0, s0 };
                        double[] segB = new double[] { s0, totL };
                        for (int s = 0; s < 2; s++)
                        {
                            if (segB[s] - segA[s] < 1.0)
                            {
                                continue;
                            }
                            CutPoint mid = OffsetAndPaths.PathAt(usePath, 0.5 * (segA[s] + segB[s]));
                            if (CurvesAndHits.InsidePoly(mid, V, B) &&
                                CurvesAndHits.DistToOutline(mid, V, B) >= 0.5)
                            {
                                List<CutPoint> sp = OffsetAndPaths.PathSlice(usePath, segA[s], segB[s]);
                                if (sp.Count >= 2)
                                {
                                    CutChordItem pc = new CutChordItem();
                                    pc.P0 = sp[0];
                                    pc.P1 = sp[sp.Count - 1];
                                    pc.Path = sp;
                                    pc.OnBnd0 = Math.Abs(segA[s] - s0) < 1e-6;
                                    pc.OnBnd1 = Math.Abs(segB[s] - s0) < 1e-6;
                                    partialCuts.Add(pc);
                                }
                            }
                        }
                    }
                    else
                    {
                        double totL = PolylineLen(tpath);
                        if (totL >= 1.0)
                        {
                            CutPoint mid = OffsetAndPaths.PathAt(tpath, 0.5 * totL);
                            if (CurvesAndHits.InsidePoly(mid, V, B) &&
                                CurvesAndHits.DistToOutline(mid, V, B) >= 0.5 &&
                                CurvesAndHits.InsidePoly(tpath[0], V, B) &&
                                CurvesAndHits.InsidePoly(tpath[tpath.Count - 1], V, B))
                            {
                                CutChordItem pc = new CutChordItem();
                                pc.P0 = tpath[0];
                                pc.P1 = tpath[tpath.Count - 1];
                                pc.Path = new List<CutPoint>(tpath);
                                partialCuts.Add(pc);
                            }
                        }
                    }
                }
                else
                {
                    List<CutPoint> pts = CurvesAndHits.TieHits(tp, tq, V, B);
                    if (pts.Count < 2)
                    {
                        CutPoint mid0 = new CutPoint(0.5 * (tp.X + tq.X), 0.5 * (tp.Y + tq.Y));
                        if (CurvesAndHits.InsidePoly(mid0, V, B) &&
                            CurvesAndHits.DistToOutline(mid0, V, B) >= 0.5)
                        {
                            CutSegPair ext = OffsetAndPaths.ExtendSegEnds(tp, tq, CurvesAndHits.TIE_EXTEND_MM);
                            List<CutPoint> epts = CurvesAndHits.TieHits(ext.P, ext.Q, V, B);
                            if (epts.Count >= 1)
                            {
                                List<CutPoint> kept = new List<CutPoint>();
                                for (int ei = 0; ei < epts.Count; ei++)
                                {
                                    if (OffsetAndPaths.PointToSegDist(epts[ei], tp, tq) <= CurvesAndHits.TIE_EXTEND_MM + 0.05)
                                    {
                                        kept.Add(epts[ei]);
                                    }
                                }
                                pts = kept;
                            }
                        }
                    }
                    if (pts.Count >= 2)
                    {
                        for (int k = 0; k < pts.Count - 1; k++)
                        {
                            CutPoint p0 = pts[k];
                            CutPoint p1 = pts[k + 1];
                            if (AcutGeometry.Dist(p0, p1) < 1e-9)
                            {
                                continue;
                            }
                            CutPoint mid = new CutPoint(0.5 * (p0.X + p1.X), 0.5 * (p0.Y + p1.Y));
                            if (!CurvesAndHits.InsidePoly(mid, V, B) ||
                                CurvesAndHits.DistToOutline(mid, V, B) < 0.5)
                            {
                                nOnEdge++;
                                continue;
                            }
                            CutChordItem ch = new CutChordItem();
                            ch.P0 = p0;
                            ch.P1 = p1;
                            chords.Add(ch);
                        }
                    }
                    else if (pts.Count == 1)
                    {
                        CutPoint hp = pts[0];
                        CutPoint[] ends = new CutPoint[] { tp, tq };
                        for (int s = 0; s < 2; s++)
                        {
                            CutPoint ep = ends[s];
                            if (AcutGeometry.Dist(hp, ep) < 1.0)
                            {
                                continue;
                            }
                            CutPoint mid = new CutPoint(0.5 * (hp.X + ep.X), 0.5 * (hp.Y + ep.Y));
                            if (CurvesAndHits.InsidePoly(mid, V, B) &&
                                CurvesAndHits.DistToOutline(mid, V, B) >= 0.5)
                            {
                                List<CutPoint> sp = new List<CutPoint>(2);
                                sp.Add(hp);
                                sp.Add(ep);
                                CutChordItem pc = new CutChordItem();
                                pc.P0 = hp;
                                pc.P1 = ep;
                                pc.Path = sp;
                                pc.OnBnd0 = true;
                                pc.OnBnd1 = false;
                                partialCuts.Add(pc);
                            }
                        }
                    }
                    else if (AcutGeometry.Dist(tp, tq) >= 1.0)
                    {
                        CutPoint mid = new CutPoint(0.5 * (tp.X + tq.X), 0.5 * (tp.Y + tq.Y));
                        if (CurvesAndHits.InsidePoly(mid, V, B) &&
                            CurvesAndHits.DistToOutline(mid, V, B) >= 0.5 &&
                            CurvesAndHits.InsidePoly(tp, V, B) &&
                            CurvesAndHits.InsidePoly(tq, V, B))
                        {
                            List<CutPoint> sp = new List<CutPoint>(2);
                            sp.Add(tp);
                            sp.Add(tq);
                            CutChordItem pc = new CutChordItem();
                            pc.P0 = tp;
                            pc.P1 = tq;
                            pc.Path = sp;
                            partialCuts.Add(pc);
                        }
                    }
                }

                for (int ci = 0; ci < chords.Count; ci++)
                {
                    CutChordItem ch = chords[ci];
                    bool onVertex = false;
                    CutPoint[] chkPts = new CutPoint[] { ch.P0, ch.P1 };
                    for (int pi = 0; pi < 2; pi++)
                    {
                        double minD = double.MaxValue;
                        for (int vi = 0; vi < V.Count; vi++)
                        {
                            double dv = AcutGeometry.Dist(chkPts[pi], V[vi]);
                            if (dv < minD) minD = dv;
                        }
                        if (minD < 1e-3)
                        {
                            onVertex = true;
                            break;
                        }
                    }
                    if (onVertex)
                    {
                        CutPoint midCh;
                        if (ch.Path != null && ch.Path.Count >= 2)
                        {
                            midCh = OffsetAndPaths.PathAt(ch.Path, 0.5 * PolylineLen(ch.Path));
                        }
                        else if (Math.Abs(ch.Bulge) >= 1e-12)
                        {
                            midCh = CurvesAndHits.ArcMid(ch.P0, ch.P1, ch.Bulge);
                        }
                        else
                        {
                            midCh = new CutPoint(0.5 * (ch.P0.X + ch.P1.X), 0.5 * (ch.P0.Y + ch.P1.Y));
                        }
                        if (!(CurvesAndHits.InsidePoly(midCh, V, B) &&
                              CurvesAndHits.DistToOutline(midCh, V, B) >= 0.5))
                        {
                            nVertex++;
                            continue;
                        }
                    }
                    myTies.Add(ch);
                }
            }

            List<CutTie> rawTieList = new List<CutTie>(myTies.Count);
            for (int i = 0; i < myTies.Count; i++)
            {
                rawTieList.Add(myTies[i].ToCutTie());
            }
            CutDedupeResult ded = OffsetAndPaths.DedupeTies(rawTieList);
            List<CutChordItem> keptChords = new List<CutChordItem>(ded.Kept.Count);
            for (int i = 0; i < ded.Kept.Count; i++)
            {
                CutTie kt = ded.Kept[i];
                CutChordItem item = new CutChordItem();
                item.P0 = kt.P0;
                item.P1 = kt.P1;
                item.Path = kt.Path;
                item.Bulge = kt.Bulge;
                keptChords.Add(item);
            }
            myTies = keptChords;

            int nDup = ded.Dropped;
            List<string> notes = new List<string>();
            if (nPath > 0) notes.Add(nPath.ToString() + " 条多段线按整条路径求交");
            if (nOnEdge > 0) notes.Add(nOnEdge.ToString() + " 条贴边走");
            if (nVertex > 0) notes.Add(nVertex.ToString() + " 条落在顶点上");
            if (nDup > 0) notes.Add(nDup.ToString() + " 条和别的线重合");
            AddLog(
                logs,
                "  切割线 " + myTies.Count.ToString() + " 条" +
                (notes.Count > 0 ? "（另有 " + string.Join("、", notes.ToArray()) + "）" : ""));
            if (myTies.Count == 0 && nNear > 0)
            {
                AddLog(
                    logs,
                    "  !! 附近 " + nNear.ToString() +
                    " 条切割线都没用上：贴边走、端点落在轮廓上，或没有两端穿过轮廓。");
            }
            return myTies.Count > 0 || partialCuts.Count > 0;
        }

        // V2 Source: src/autocut_planner.py:72-89 (_arc_hits)
        private static List<double> ArcEdgeHits(
            CutPoint ap0,
            CutPoint ap1,
            double abul,
            List<CutPoint> V,
            List<double> B,
            int N,
            List<CutBBox> edgeBbs)
        {
            CutBBox abb = AcutGeometry.SegBboxExact(ap0, ap1, abul);
            List<double> found = new List<double>();
            for (int si = 0; si < N; si++)
            {
                CutBBox eb = edgeBbs[si];
                if (abb.MinX > eb.MaxX + 1e-3 || eb.MinX > abb.MaxX + 1e-3 ||
                    abb.MinY > eb.MaxY + 1e-3 || eb.MinY > abb.MaxY + 1e-3)
                {
                    continue;
                }
                List<CutHit> hits = AcutGeometry.ArcArcHits(ap0, ap1, abul, V[si], V[(si + 1) % N], B[si]);
                for (int hi = 0; hi < hits.Count; hi++)
                {
                    found.Add(hits[hi].T);
                }
            }
            found.Sort();
            List<double> ded = new List<double>();
            for (int i = 0; i < found.Count; i++)
            {
                if (ded.Count > 0 && Math.Abs(found[i] - ded[ded.Count - 1]) < 1e-7)
                {
                    continue;
                }
                ded.Add(found[i]);
            }
            return ded;
        }

    }
}
