using System;
using System.Collections.Generic;
using PureCS.Core.Cut;

namespace PureCS.Tools.CutPart1Unit
{
    public static class Program
    {
        private static int _passed;
        private static int _failed;

        private static void Assert(bool cond, string msg)
        {
            if (cond)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + msg);
            }
        }

        private static void AssertNear(double actual, double expected, double tol, string msg)
        {
            if (Math.Abs(actual - expected) <= tol)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + msg + " (expected=" + expected + ", actual=" + actual + ", tol=" + tol + ")");
            }
        }

        private static void AssertPtNear(CutPoint actual, CutPoint expected, double tol, string msg)
        {
            double d = AcutGeometry.Dist(actual, expected);
            if (d <= tol)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + msg + " (expected=(" + expected.X + "," + expected.Y + "), actual=(" + actual.X + "," + actual.Y + "), dist=" + d + ")");
            }
        }

        private static List<CutPoint> MakeRect(double x0, double y0, double x1, double y1, bool ccw)
        {
            List<CutPoint> pts = new List<CutPoint>(4);
            if (ccw)
            {
                pts.Add(new CutPoint(x0, y0));
                pts.Add(new CutPoint(x1, y0));
                pts.Add(new CutPoint(x1, y1));
                pts.Add(new CutPoint(x0, y1));
            }
            else
            {
                pts.Add(new CutPoint(x0, y0));
                pts.Add(new CutPoint(x0, y1));
                pts.Add(new CutPoint(x1, y1));
                pts.Add(new CutPoint(x1, y0));
            }
            return pts;
        }

        private static List<double> Zeros(int n)
        {
            List<double> b = new List<double>(n);
            for (int i = 0; i < n; i++) b.Add(0.0);
            return b;
        }

        private static void TestDistAndHypot()
        {
            CutPoint a = new CutPoint(1.0, 2.0);
            CutPoint b = new CutPoint(4.0, 6.0);
            AssertNear(AcutGeometry.Hypot(3.0, 4.0), 5.0, 1e-12, "hypot 3-4-5");
            AssertNear(AcutGeometry.Dist(a, b), 5.0, 1e-12, "dist 3-4-5");
            AssertNear(AcutGeometry.Dist(a, b), AcutGeometry.Dist(b, a), 1e-12, "dist symmetry");
            AssertNear(AcutGeometry.Dist(a, a), 0.0, 1e-12, "dist zero");
            AssertNear(AcutGeometry.PointToSegDist(5.0, 3.0, new CutPoint(0.0, 0.0), new CutPoint(10.0, 0.0), 1e-9), 3.0, 1e-12, "point to seg perpendicular");
            AssertNear(AcutGeometry.PointToSegDist(-3.0, 4.0, new CutPoint(0.0, 0.0), new CutPoint(10.0, 0.0), 1e-9), 5.0, 1e-12, "point to seg endpoint clamp");
        }

        private static void TestArcPrimitivesAndSymmetry()
        {
            CutPoint p0 = new CutPoint(0.0, 0.0);
            CutPoint p1 = new CutPoint(10.0, 0.0);
            CutArcParams ap = AcutGeometry.ArcParams(p0, p1, 1.0);
            Assert(ap != null, "semicircle ArcParams not null");
            AssertPtNear(ap.Center, new CutPoint(5.0, 0.0), 1e-9, "semicircle center");
            AssertNear(ap.Radius, 5.0, 1e-9, "semicircle radius");
            AssertNear(Math.Abs(ap.Sweep), Math.PI, 1e-9, "semicircle sweep magnitude");

            // Negative bulge mirrors arc across chord
            CutArcParams apNeg = AcutGeometry.ArcParams(p0, p1, -1.0);
            Assert(apNeg != null, "negative semicircle ArcParams not null");
            AssertNear(apNeg.Radius, ap.Radius, 1e-9, "negative bulge preserves radius");
            AssertNear(apNeg.Sweep, -ap.Sweep, 1e-9, "negative bulge negates sweep");

            CutPoint midPos = AcutGeometry.ArcPointAt(p0, p1, 1.0, 0.5);
            CutPoint midNeg = AcutGeometry.ArcPointAt(p0, p1, -1.0, 0.5);
            AssertPtNear(midPos, new CutPoint(5.0, -5.0), 1e-9, "arc mid positive bulge=1 (CCW from right to left bottom)");
            AssertNear(midPos.Y, -midNeg.Y, 1e-9, "arc mid vertical symmetry under bulge sign flip");
            AssertPtNear(AcutGeometry.ArcPointAt(p0, p1, 1.0, 0.0), p0, 1e-9, "arc point at t=0");
            AssertPtNear(AcutGeometry.ArcPointAt(p0, p1, 1.0, 1.0), p1, 1e-9, "arc point at t=1");

            double sub = AcutGeometry.ArcSubBulge(1.0, 0.0, 0.5);
            AssertNear(sub, Math.Tan(Math.PI / 8.0), 1e-9, "sub-bulge of half semicircle is tan(pi/8)");
            Assert(AcutGeometry.ArcParams(p0, p1, 0.0) == null, "zero bulge returns null ArcParams");
            Assert(AcutGeometry.ArcParams(p0, p0, 1.0) == null, "degenerate coincident arc returns null");
        }

        private static void TestSignedAreaAndClosedCheck()
        {
            List<CutPoint> ccw = MakeRect(0.0, 0.0, 10.0, 5.0, true);
            List<CutPoint> cw = MakeRect(0.0, 0.0, 10.0, 5.0, false);
            double aCcw = AcutGeometry.SignedArea(ccw, Zeros(4));
            double aCw = AcutGeometry.SignedArea(cw, Zeros(4));
            AssertNear(aCcw, 50.0, 1e-9, "CCW rect signed area = +50");
            AssertNear(aCw, -50.0, 1e-9, "CW rect signed area = -50");
            AssertNear(AcutGeometry.AreaExact(ccw, Zeros(4)), 50.0, 1e-9, "AreaExact rect = 50");
            AssertNear(aCcw, -aCw, 1e-9, "orientation flip negates signed area");
            Assert(AcutGeometry.ClosedHasArea(ccw, Zeros(4), 1e-6), "rect ClosedHasArea true");

            // Semicircle represented by 2 vertices and bulges [1.0, 0.0]
            List<CutPoint> semiPts = new List<CutPoint>();
            semiPts.Add(new CutPoint(0.0, 0.0));
            semiPts.Add(new CutPoint(10.0, 0.0));
            List<double> semiBul = new List<double>();
            semiBul.Add(1.0);
            semiBul.Add(0.0);
            AssertNear(AcutGeometry.AreaExact(semiPts, semiBul), 0.5 * Math.PI * 25.0, 1e-8, "semicircle area pi*r^2/2");

            // Degenerate collinear polygon
            List<CutPoint> col = new List<CutPoint>();
            col.Add(new CutPoint(0.0, 0.0));
            col.Add(new CutPoint(5.0, 0.0));
            col.Add(new CutPoint(10.0, 0.0));
            AssertNear(AcutGeometry.AreaExact(col, Zeros(3)), 0.0, 1e-9, "collinear area zero");
            Assert(!AcutGeometry.ClosedHasArea(col, Zeros(3), 1e-6), "collinear ClosedHasArea false");
        }

        private static void TestBboxExactAndFiniteOrNone()
        {
            CutBBox semiBb = AcutGeometry.SegBboxExact(new CutPoint(0.0, 0.0), new CutPoint(10.0, 0.0), -1.0);
            AssertNear(semiBb.MinX, 0.0, 1e-9, "semi bbox minX");
            AssertNear(semiBb.MaxX, 10.0, 1e-9, "semi bbox maxX");
            AssertNear(semiBb.MinY, 0.0, 1e-9, "semi bbox minY");
            AssertNear(semiBb.MaxY, 5.0, 1e-9, "semi bbox maxY");

            List<CutPoint> pts = MakeRect(-2.0, -3.0, 4.0, 7.0, true);
            CutBBox pb = AcutGeometry.PointsBbox(pts);
            AssertNear(pb.MinX, -2.0, 1e-9, "PointsBbox minX");
            AssertNear(pb.MinY, -3.0, 1e-9, "PointsBbox minY");
            AssertNear(pb.MaxX, 4.0, 1e-9, "PointsBbox maxX");
            AssertNear(pb.MaxY, 7.0, 1e-9, "PointsBbox maxY");

            Assert(AcutGeometry.FiniteOrNone(null) == null, "FiniteOrNone null");
            Assert(AcutGeometry.FiniteOrNone(double.NaN) == null, "FiniteOrNone NaN");
            Assert(AcutGeometry.FiniteOrNone(double.PositiveInfinity) == null, "FiniteOrNone +Inf");
            Assert(AcutGeometry.FiniteOrNone(double.NegativeInfinity) == null, "FiniteOrNone -Inf");
            AssertNear(AcutGeometry.FiniteOrNone(3.25).Value, 3.25, 1e-12, "FiniteOrNone valid double");
        }

        private static void TestIntersections()
        {
            List<CutHit> hh = AcutGeometry.SegSegHits(
                new CutPoint(0.0, 0.0), new CutPoint(10.0, 10.0),
                new CutPoint(0.0, 10.0), new CutPoint(10.0, 0.0), 1e-9);
            Assert(hh.Count == 1, "SegSegHits X crossing count=1");
            AssertPtNear(hh[0].Point, new CutPoint(5.0, 5.0), 1e-9, "SegSegHits midpoint");
            AssertNear(hh[0].T, 0.5, 1e-9, "SegSegHits T=0.5");
            AssertNear(hh[0].U, 0.5, 1e-9, "SegSegHits U=0.5");

            List<CutHit> par = AcutGeometry.SegSegHits(
                new CutPoint(0.0, 0.0), new CutPoint(10.0, 0.0),
                new CutPoint(0.0, 2.0), new CutPoint(10.0, 2.0), 1e-9);
            Assert(par.Count == 0, "parallel SegSegHits empty");

            // Line crossing upper semicircle (radius 5, center (0,0), endpoints (5,0)->(-5,0), bulge=1)
            List<CutHit> la = AcutGeometry.LineArcHits(
                new CutPoint(-10.0, 3.0), new CutPoint(10.0, 3.0),
                new CutPoint(5.0, 0.0), new CutPoint(-5.0, 0.0), 1.0, 1e-9);
            Assert(la.Count == 2, "LineArcHits horizontal y=3 intersects r=5 semicircle twice");
            if (la.Count == 2)
            {
                AssertNear(Math.Abs(la[0].Point.X), 4.0, 1e-8, "LineArcHits x=+/-4 (1)");
                AssertNear(Math.Abs(la[1].Point.X), 4.0, 1e-8, "LineArcHits x=+/-4 (2)");
                AssertNear(la[0].Point.X + la[1].Point.X, 0.0, 1e-8, "LineArcHits symmetric about y-axis");
            }

            // Two unit-radius arcs intersecting at (0.5, sqrt(3)/2)
            List<CutHit> aa = AcutGeometry.ArcArcHits(
                new CutPoint(1.0, 0.0), new CutPoint(-1.0, 0.0), 1.0,
                new CutPoint(2.0, 0.0), new CutPoint(0.0, 0.0), 1.0, 1e-9);
            Assert(aa.Count == 1, "ArcArcHits two upper semicircles intersect once");
            if (aa.Count == 1)
            {
                AssertPtNear(aa[0].Point, new CutPoint(0.5, Math.Sqrt(3.0) * 0.5), 1e-8, "ArcArcHits analytic intersection");
            }
        }

        private static void TestPerimeterAndCleanPolyline()
        {
            List<CutPoint> sq = MakeRect(0.0, 0.0, 10.0, 10.0, true);
            AssertNear(AcutGeometry.PolylinePerimeter(sq, Zeros(4), true), 40.0, 1e-9, "square closed perimeter=40");
            AssertNear(AcutGeometry.PolylinePerimeter(sq, Zeros(4), false), 30.0, 1e-9, "square open perimeter=30");

            List<CutPoint> semi = new List<CutPoint>();
            semi.Add(new CutPoint(0.0, 0.0));
            semi.Add(new CutPoint(10.0, 0.0));
            List<double> sb = new List<double>();
            sb.Add(1.0);
            sb.Add(0.0);
            AssertNear(AcutGeometry.PolylinePerimeter(semi, sb, true), 10.0 + 5.0 * Math.PI, 1e-8, "semicircle perimeter=2r+pi*r");

            // Duplicate consecutive vertex removed
            List<CutPoint> dirty = new List<CutPoint>();
            dirty.Add(new CutPoint(0.0, 0.0));
            dirty.Add(new CutPoint(0.0, 0.0));
            dirty.Add(new CutPoint(10.0, 0.0));
            dirty.Add(new CutPoint(10.0, 10.0));
            dirty.Add(new CutPoint(0.0, 10.0));
            dirty.Add(new CutPoint(0.0, 0.0));
            CutPolyline cleaned = AcutGeometry.CleanPolylineVertices(dirty, Zeros(dirty.Count), true, 1e-6);
            Assert(cleaned.Points.Count == 4, "CleanPolylineVertices strips duplicate & closing duplicate");
            AssertNear(AcutGeometry.AreaExact(cleaned.Points, cleaned.Bulges), 100.0, 1e-8, "cleaned square preserves area");
        }

        private static void TestCurvesAndHits()
        {
            CutPoint p0 = new CutPoint(0.0, 0.0);
            CutPoint p1 = new CutPoint(10.0, 0.0);
            CutPoint mid = CurvesAndHits.ArcMid(p0, p1, -1.0);
            AssertPtNear(mid, new CutPoint(5.0, 5.0), 1e-9, "ArcMid negative semicircle");

            CutPoint ts = CurvesAndHits.TangStart(p0, p1, 0.0);
            CutPoint te = CurvesAndHits.TangEnd(p0, p1, 0.0);
            AssertPtNear(ts, new CutPoint(1.0, 0.0), 1e-9, "line TangStart");
            AssertPtNear(te, new CutPoint(1.0, 0.0), 1e-9, "line TangEnd");

            CutPoint ats = CurvesAndHits.TangStart(p0, p1, -1.0);
            AssertNear(AcutGeometry.Hypot(ats.X, ats.Y), 1.0, 1e-9, "arc TangStart unit length");
            AssertPtNear(ats, new CutPoint(0.0, 1.0), 1e-9, "upper semicircle TangStart points +Y");

            List<CutPoint> sq = MakeRect(0.0, 0.0, 10.0, 10.0, true);
            List<double> zb = Zeros(4);
            Assert(CurvesAndHits.InsidePoly(new CutPoint(5.0, 5.0), sq, zb, 32), "center inside square");
            Assert(!CurvesAndHits.InsidePoly(new CutPoint(15.0, 5.0), sq, zb, 32), "outside point rejected");
            AssertNear(CurvesAndHits.DistToOutline(new CutPoint(5.0, 2.0), sq, zb), 2.0, 1e-9, "DistToOutline interior point");

            CutNearestResult nr = CurvesAndHits.NearestT(new CutPoint(2.5, 4.0), p0, p1, 0.0);
            AssertNear(nr.T, 0.25, 1e-9, "NearestT line t=0.25");
            AssertNear(nr.Dist, 4.0, 1e-9, "NearestT line dist=4");

            List<double> sl = CurvesAndHits.SegLineHits(new CutPoint(0.0, 0.0), new CutPoint(10.0, 10.0), new CutPoint(0.0, 5.0), new CutPoint(10.0, 5.0));
            Assert(sl.Count == 1, "SegLineHits single hit");
            if (sl.Count == 1) AssertNear(sl[0], 0.5, 1e-9, "SegLineHits t=0.5");

            List<CutPoint> th = CurvesAndHits.TieHits(new CutPoint(-2.0, 5.0), new CutPoint(12.0, 5.0), sq, zb);
            Assert(th.Count == 2, "TieHits horizontal across square gives 2 hits");
        }

        private static void TestOffsetIntersectionsAndAngDiff()
        {
            CutPoint? ll = OffsetAndPaths.LineLine(
                new CutPoint(0.0, 0.0), new CutPoint(10.0, 0.0),
                new CutPoint(3.0, -5.0), new CutPoint(3.0, 5.0));
            Assert(ll.HasValue, "LineLine perpendicular intersects");
            AssertPtNear(ll.Value, new CutPoint(3.0, 0.0), 1e-9, "LineLine point (3,0)");

            CutPoint? llPar = OffsetAndPaths.LineLine(
                new CutPoint(0.0, 0.0), new CutPoint(10.0, 0.0),
                new CutPoint(0.0, 1.0), new CutPoint(10.0, 1.0));
            Assert(!llPar.HasValue, "LineLine parallel returns null");

            List<CutPoint> lc = OffsetAndPaths.LineCircle(
                new CutPoint(-10.0, 0.0), new CutPoint(10.0, 0.0),
                new CutPoint(0.0, 0.0), 5.0);
            Assert(lc.Count == 2, "LineCircle diameter gives 2 hits");

            CutPoint? cc = OffsetAndPaths.CircleCircleNear(
                new CutPoint(0.0, 0.0), 5.0,
                new CutPoint(6.0, 0.0), 5.0,
                new CutPoint(3.0, 10.0));
            Assert(cc.HasValue, "CircleCircleNear finds upper hit");
            AssertPtNear(cc.Value, new CutPoint(3.0, 4.0), 1e-9, "CircleCircleNear (3,4)");

            double ad = OffsetAndPaths.AngDiff(-Math.PI + 0.1, Math.PI - 0.1);
            AssertNear(ad, 0.2, 1e-9, "AngDiff wraps across +-pi");

            CutOffsetCurve cLine = CutOffsetCurve.Line(new CutPoint(0.0, 3.0), new CutPoint(10.0, 3.0));
            CutOffsetCurve cCirc = CutOffsetCurve.Circle(new CutPoint(0.0, 0.0), 5.0, true, new CutPoint(4.0, 3.0));
            CutPoint? ic = OffsetAndPaths.IntersectOffsetCurves(cLine, cCirc, new CutPoint(4.0, 3.0));
            Assert(ic.HasValue, "IntersectOffsetCurves line-circle found");
            AssertPtNear(ic.Value, new CutPoint(4.0, 3.0), 1e-8, "IntersectOffsetCurves exact (4,3)");
        }

        private static void TestGrowPieceAndPaths()
        {
            List<CutPoint> sq = MakeRect(0.0, 0.0, 10.0, 10.0, true);
            List<bool> flags = new List<bool>();
            flags.Add(true);
            flags.Add(true);
            flags.Add(true);
            flags.Add(true);
            CutGrowResult gr = OffsetAndPaths.GrowPiece(sq, Zeros(4), flags, 1.0);
            Assert(gr.BadCount == 0, "GrowPiece square outward BadCount=0");
            AssertNear(AcutGeometry.AreaExact(gr.Points, gr.Bulges), 144.0, 1e-6, "GrowPiece 10x10 by 1 gives 12x12=144");

            List<CutPoint> linePath = new List<CutPoint>();
            linePath.Add(new CutPoint(0.0, 0.0));
            linePath.Add(new CutPoint(10.0, 0.0));
            List<CutPoint> rs = OffsetAndPaths.ResamplePath(linePath, 10);
            Assert(rs.Count == 10, "ResamplePath n=10 gives 10 points");
            Assert(OffsetAndPaths.SamePath(linePath, rs, 1e-6), "SamePath accepts resampled straight path");
            AssertPtNear(OffsetAndPaths.PathAt(linePath, 5.0), new CutPoint(5.0, 0.0), 1e-9, "PathAt s=5.0 on length-10 line");
            List<CutPoint> sl = OffsetAndPaths.PathSlice(linePath, 2.0, 8.0);
            AssertPtNear(sl[0], new CutPoint(2.0, 0.0), 1e-9, "PathSlice start s0=2.0");
            AssertPtNear(sl[sl.Count - 1], new CutPoint(8.0, 0.0), 1e-9, "PathSlice end s1=8.0");
        }

        private static void TestSpatialShiftAndCrossings()
        {
            List<CutPoint> sq = MakeRect(0.0, 0.0, 10.0, 10.0, true);
            Assert(OffsetAndPaths.OutlineCrossings(sq, Zeros(4), 16) == 0, "square has 0 self-crossings");

            // Figure-8 bowtie has 1 self-crossing
            List<CutPoint> bow = new List<CutPoint>();
            bow.Add(new CutPoint(0.0, 0.0));
            bow.Add(new CutPoint(10.0, 10.0));
            bow.Add(new CutPoint(10.0, 0.0));
            bow.Add(new CutPoint(0.0, 10.0));
            Assert(OffsetAndPaths.OutlineCrossings(bow, Zeros(4), 16) >= 1, "figure-8 has self-crossing");

            CutSegPair ext = OffsetAndPaths.ExtendSegEnds(new CutPoint(0.0, 0.0), new CutPoint(10.0, 0.0), 2.0);
            AssertPtNear(ext.P, new CutPoint(-2.0, 0.0), 1e-9, "ExtendSegEnds P");
            AssertPtNear(ext.Q, new CutPoint(12.0, 0.0), 1e-9, "ExtendSegEnds Q");

            List<CutTie> ties = new List<CutTie>();
            CutTie t1 = new CutTie();
            t1.P0 = new CutPoint(0.0, 0.0); t1.P1 = new CutPoint(10.0, 0.0); t1.Handle = "T1";
            CutTie t2 = new CutTie();
            t2.P0 = new CutPoint(10.0, 0.0); t2.P1 = new CutPoint(0.0, 0.0); t2.Handle = "T2";
            CutTie t3 = new CutTie();
            t3.P0 = new CutPoint(50.0, 50.0); t3.P1 = new CutPoint(60.0, 50.0); t3.Handle = "T3";
            ties.Add(t1); ties.Add(t2); ties.Add(t3);

            CutDedupeResult dr = OffsetAndPaths.DedupeTies(ties, 1e-4);
            Assert(dr.Dropped == 1 && dr.Kept.Count == 2, "DedupeTies drops reversed duplicate");

            // Small tie list (< 24) returns null grid and QueryTieGrid falls back safely
            CutTieGrid smallGrid = OffsetAndPaths.BuildTieGrid(dr.Kept, 10.0);
            Assert(smallGrid == null, "BuildTieGrid returns null below 24 ties threshold");
            List<CutTie> qSmall = OffsetAndPaths.QueryTieGrid(dr.Kept, smallGrid, new CutBBox(-1.0, -1.0, 11.0, 1.0), 0.5);
            Assert(qSmall.Count == dr.Kept.Count, "QueryTieGrid null-grid falls back to all ties");

            // Large tie list (>= 24) builds spatial grid and filters to nearby tie
            List<CutTie> manyTies = new List<CutTie>();
            CutTie nearTie = new CutTie();
            nearTie.P0 = new CutPoint(0.0, 0.0); nearTie.P1 = new CutPoint(10.0, 0.0); nearTie.Handle = "NEAR";
            nearTie.Bb = new CutBBox(0.0, 0.0, 10.0, 0.0); nearTie.HasBb = true;
            manyTies.Add(nearTie);
            for (int i = 0; i < 30; i++)
            {
                CutTie ft = new CutTie();
                double baseX = 500.0 + i * 50.0;
                ft.P0 = new CutPoint(baseX, 500.0);
                ft.P1 = new CutPoint(baseX + 10.0, 500.0);
                ft.Bb = new CutBBox(baseX, 500.0, baseX + 10.0, 500.0);
                ft.HasBb = true;
                ft.Handle = "FAR" + i;
                manyTies.Add(ft);
            }
            CutTieGrid grid = OffsetAndPaths.BuildTieGrid(manyTies, 20.0);
            Assert(grid != null, "BuildTieGrid builds grid for >= 24 ties");
            List<CutTie> q = OffsetAndPaths.QueryTieGrid(manyTies, grid, new CutBBox(-1.0, -1.0, 11.0, 1.0), 0.5);
            Assert(q.Count == 1 && q[0].Handle == "NEAR", "TieGrid queries only nearby tie");

            List<CutTie> shifted = OffsetAndPaths.ShiftTiesLocal(dr.Kept, 100.0, 200.0);
            AssertPtNear(shifted[0].P0, new CutPoint(-100.0, -200.0), 1e-9, "ShiftTiesLocal translates P0 by (-ox,-oy)");
            AssertPtNear(shifted[0].P1, new CutPoint(-90.0, -200.0), 1e-9, "ShiftTiesLocal translates P1 by (-ox,-oy)");

            CutSanitizeResult sr = OffsetAndPaths.SanitizeClosedContour(
                new List<CutPoint>(new CutPoint[] { new CutPoint(0, 0), new CutPoint(0, 0), new CutPoint(10, 0), new CutPoint(10, 10), new CutPoint(0, 10) }),
                Zeros(5), 1e-5, 1e-5);
            Assert(sr.Points.Count == 4 && sr.RemovedCount >= 1, "SanitizeClosedContour removes duplicate vertex");
        }

        private static void TestArcPolyAndSplitPolyline()
        {
            List<CutPoint> ap = OffsetAndPaths.ArcPolyTol(new CutPoint(0.0, 0.0), new CutPoint(10.0, 0.0), -1.0, 0.05, 8);
            Assert(ap.Count >= 3, "ArcPolyTol produces dense polyline");
            AssertPtNear(ap[0], new CutPoint(0.0, 0.0), 1e-9, "ArcPolyTol start matches");
            AssertPtNear(ap[ap.Count - 1], new CutPoint(10.0, 0.0), 1e-9, "ArcPolyTol end matches");
            for (int i = 0; i < ap.Count; i++)
            {
                double rad = AcutGeometry.Dist(ap[i], new CutPoint(5.0, 0.0));
                AssertNear(rad, 5.0, 1e-6, "ArcPolyTol vertex lies on exact circle");
            }

            List<CutPoint> pl = new List<CutPoint>();
            pl.Add(new CutPoint(0.0, 0.0));
            pl.Add(new CutPoint(10.0, 0.0));
            Dictionary<int, List<CutSplitMark>> marks = new Dictionary<int, List<CutSplitMark>>();
            List<CutSplitMark> m0 = new List<CutSplitMark>();
            m0.Add(new CutSplitMark(0.5, 2));
            marks[0] = m0;
            List<CutSplitPart> parts = OffsetAndPaths.SplitPolyline(pl, marks, 0, 1);
            Assert(parts.Count == 2, "SplitPolyline splits segment at midpoint into 2 parts");
            Assert(parts[0].NodeA == 0 && parts[0].NodeB == 2 && parts[1].NodeA == 2 && parts[1].NodeB == 1, "SplitPolyline preserves node topology");
        }

        private static void TestEulerAndPruneDangle()
        {
            // Single square: V=4, E=4, C=1 => F = E - V + C + 1 = 2
            List<CutEdge> sqEdges = new List<CutEdge>();
            sqEdges.Add(new CutEdge(0, 1, false));
            sqEdges.Add(new CutEdge(1, 2, false));
            sqEdges.Add(new CutEdge(2, 3, false));
            sqEdges.Add(new CutEdge(3, 0, false));
            Assert(OffsetAndPaths.EulerExpectedFaces(null, sqEdges) == 2, "Euler square = 2 faces");

            // Bisected square: V=4, E=5, C=1 => F = 3
            sqEdges.Add(new CutEdge(0, 2, true));
            Assert(OffsetAndPaths.EulerExpectedFaces(null, sqEdges) == 3, "Euler bisected square = 3 faces");

            // Two disjoint squares: V=8, E=8, C=2 => F = 3
            List<CutEdge> twoSq = new List<CutEdge>();
            twoSq.Add(new CutEdge(0, 1, false)); twoSq.Add(new CutEdge(1, 2, false));
            twoSq.Add(new CutEdge(2, 3, false)); twoSq.Add(new CutEdge(3, 0, false));
            twoSq.Add(new CutEdge(4, 5, false)); twoSq.Add(new CutEdge(5, 6, false));
            twoSq.Add(new CutEdge(6, 7, false)); twoSq.Add(new CutEdge(7, 4, false));
            Assert(OffsetAndPaths.EulerExpectedFaces(null, twoSq) == 3, "Euler two disjoint squares = 3 faces");

            // Prune dangling cut edge attached at internal node 5 (boundaryNodeCount=4)
            List<CutEdge> withDangle = new List<CutEdge>();
            CutEdge e0 = new CutEdge(0, 1, false); e0.Tag = "b0";
            CutEdge e1 = new CutEdge(1, 2, false); e1.Tag = "b1";
            CutEdge e2 = new CutEdge(2, 3, false); e2.Tag = "b2";
            CutEdge e3 = new CutEdge(3, 0, false); e3.Tag = "b3";
            CutEdge ed = new CutEdge(0, 4, true); ed.Tag = "dangle";
            withDangle.Add(e0); withDangle.Add(e1); withDangle.Add(e2); withDangle.Add(e3); withDangle.Add(ed);
            List<CutEdge> pruned = OffsetAndPaths.PruneDangleEdges(withDangle, 4);
            Assert(pruned.Count == 4, "PruneDangleEdges removes dangling cut edge");
            for (int i = 0; i < pruned.Count; i++)
            {
                Assert(pruned[i].Tag != "dangle", "dangling edge absent after prune");
            }
        }

        public static int Main()
        {
            TestDistAndHypot();
            TestArcPrimitivesAndSymmetry();
            TestSignedAreaAndClosedCheck();
            TestBboxExactAndFiniteOrNone();
            TestIntersections();
            TestPerimeterAndCleanPolyline();
            TestCurvesAndHits();
            TestOffsetIntersectionsAndAngDiff();
            TestGrowPieceAndPaths();
            TestSpatialShiftAndCrossings();
            TestArcPolyAndSplitPolyline();
            TestEulerAndPruneDangle();

            Console.WriteLine("CutPart1UnitRunner: PASSED=" + _passed + " FAILED=" + _failed);
            return _failed == 0 ? 0 : 1;
        }
    }
}
