using System;
using System.Collections.Generic;

namespace PureCS.Core.Cut
{
    public struct CutPoint
    {
        public double X;
        public double Y;

        public CutPoint(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    public struct CutBBox
    {
        public double MinX;
        public double MinY;
        public double MaxX;
        public double MaxY;

        public CutBBox(double minX, double minY, double maxX, double maxY)
        {
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
        }
    }

    public sealed class CutArcParams
    {
        public CutPoint Center;
        public double Radius;
        public double StartAngle;
        public double Sweep;

        public CutArcParams(CutPoint center, double radius, double startAngle, double sweep)
        {
            Center = center;
            Radius = radius;
            StartAngle = startAngle;
            Sweep = sweep;
        }
    }

    public struct CutHit
    {
        public double T;
        public double U;
        public CutPoint Point;

        public CutHit(double t, double u, CutPoint point)
        {
            T = t;
            U = u;
            Point = point;
        }
    }

    public struct CutChainHit
    {
        public double S;
        public CutPoint Point;

        public CutChainHit(double s, CutPoint point)
        {
            S = s;
            Point = point;
        }
    }

    public struct CutNearestResult
    {
        public double T;
        public double Dist;

        public CutNearestResult(double t, double dist)
        {
            T = t;
            Dist = dist;
        }
    }

    public struct CutParamHit
    {
        public double T;
        public double U;

        public CutParamHit(double t, double u)
        {
            T = t;
            U = u;
        }
    }

    public struct CutSplitMark
    {
        public double T;
        public int NodeId;

        public CutSplitMark(double t, int nodeId)
        {
            T = t;
            NodeId = nodeId;
        }
    }

    public struct CutSegPair
    {
        public CutPoint P;
        public CutPoint Q;

        public CutSegPair(CutPoint p, CutPoint q)
        {
            P = p;
            Q = q;
        }
    }

    public struct CutGridKey : IEquatable<CutGridKey>
    {
        public int X;
        public int Y;

        public CutGridKey(int x, int y)
        {
            X = x;
            Y = y;
        }

        public bool Equals(CutGridKey other)
        {
            return X == other.X && Y == other.Y;
        }

        public override bool Equals(object obj)
        {
            if (obj is CutGridKey)
            {
                return Equals((CutGridKey)obj);
            }
            return false;
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (X * 397) ^ Y;
            }
        }
    }

    public sealed class CutPolyline
    {
        public List<CutPoint> Points;
        public List<double> Bulges;

        public CutPolyline(List<CutPoint> points, List<double> bulges)
        {
            Points = points;
            Bulges = bulges;
        }
    }

    public sealed class CutOffsetCurve
    {
        public bool IsCircle;
        public CutPoint P0;
        public CutPoint P1;
        public CutPoint Center;
        public double Radius;
        public bool HasRef;
        public CutPoint Ref;

        public static CutOffsetCurve Line(CutPoint p0, CutPoint p1)
        {
            CutOffsetCurve c = new CutOffsetCurve();
            c.IsCircle = false;
            c.P0 = p0;
            c.P1 = p1;
            return c;
        }

        public static CutOffsetCurve Circle(CutPoint center, double radius, bool hasRef, CutPoint refPt)
        {
            CutOffsetCurve c = new CutOffsetCurve();
            c.IsCircle = true;
            c.Center = center;
            c.Radius = radius;
            c.HasRef = hasRef;
            c.Ref = refPt;
            return c;
        }
    }

    public sealed class CutTie
    {
        public CutPoint P0;
        public CutPoint P1;
        public CutBBox Bb;
        public bool HasBb;
        public List<CutPoint> Path;
        public double Bulge;
        public string Handle;
        public bool IsTupleStyle;

        public CutTie()
        {
        }

        public CutTie(CutPoint p0, CutPoint p1, CutBBox bb, List<CutPoint> path, double bulge)
        {
            P0 = p0;
            P1 = p1;
            Bb = bb;
            HasBb = true;
            Path = path;
            Bulge = bulge;
        }

        public CutTie Clone()
        {
            CutTie nt = new CutTie();
            nt.P0 = P0;
            nt.P1 = P1;
            nt.Bb = Bb;
            nt.HasBb = HasBb;
            nt.Bulge = Bulge;
            nt.Handle = Handle;
            nt.IsTupleStyle = IsTupleStyle;
            if (Path != null)
            {
                nt.Path = new List<CutPoint>(Path);
            }
            return nt;
        }
    }

    public sealed class CutGrowResult
    {
        public List<CutPoint> Points;
        public List<double> Bulges;
        public int BadCount;

        public CutGrowResult(List<CutPoint> points, List<double> bulges, int badCount)
        {
            Points = points;
            Bulges = bulges;
            BadCount = badCount;
        }
    }

    public sealed class CutDedupeResult
    {
        public List<CutTie> Kept;
        public int Dropped;

        public CutDedupeResult(List<CutTie> kept, int dropped)
        {
            Kept = kept;
            Dropped = dropped;
        }
    }

    public sealed class CutSharedEnd
    {
        public int TieA;
        public CutPoint PointA;
        public int TieB;
        public CutPoint PointB;

        public CutSharedEnd(int tieA, CutPoint pointA, int tieB, CutPoint pointB)
        {
            TieA = tieA;
            PointA = pointA;
            TieB = tieB;
            PointB = pointB;
        }
    }

    public sealed class CutSplitPart
    {
        public int NodeA;
        public int NodeB;
        public List<CutPoint> Points;

        public CutSplitPart(int nodeA, int nodeB, List<CutPoint> points)
        {
            NodeA = nodeA;
            NodeB = nodeB;
            Points = points;
        }
    }

    public sealed class CutEdge
    {
        public int A;
        public int B;
        public bool Cut;
        public double Bulge;
        public List<CutPoint> Path;
        public string Tag;

        public CutEdge()
        {
        }

        public CutEdge(int a, int b, bool cut)
        {
            A = a;
            B = b;
            Cut = cut;
        }
    }

    public sealed class CutSanitizeResult
    {
        public List<CutPoint> Points;
        public List<double> Bulges;
        public int RemovedCount;

        public CutSanitizeResult(List<CutPoint> points, List<double> bulges, int removedCount)
        {
            Points = points;
            Bulges = bulges;
            RemovedCount = removedCount;
        }
    }

    public sealed class CutTieGridEntry
    {
        public int Index;
        public CutTie Tie;

        public CutTieGridEntry(int index, CutTie tie)
        {
            Index = index;
            Tie = tie;
        }
    }

    public sealed class CutTieGrid
    {
        public Dictionary<CutGridKey, List<CutTieGridEntry>> Buckets;
        public List<CutTieGridEntry> Large;
        public double CellSize;

        public CutTieGrid(
            Dictionary<CutGridKey, List<CutTieGridEntry>> buckets,
            List<CutTieGridEntry> large,
            double cellSize)
        {
            Buckets = buckets;
            Large = large;
            CellSize = cellSize;
        }
    }

    public sealed class CutPiece
    {
        public string Name;
        public List<CutPoint> Points;
        public List<double> Bulges;
        public List<object> Extra;

        public CutPiece(string name, List<CutPoint> points, List<double> bulges)
        {
            Name = name;
            Points = points;
            Bulges = bulges;
        }

        public CutPiece(string name, List<CutPoint> points, List<double> bulges, List<object> extra)
        {
            Name = name;
            Points = points;
            Bulges = bulges;
            Extra = extra;
        }
    }

    public sealed class CutPlanResult
    {
        public List<CutPiece> Pieces;
    }

    // V2 Source: src/core/cut/offset_and_paths.py:442-476 (_NodeIndex)
    public sealed class CutNodeIndex
    {
        public double Tol;
        public double Cell;
        public List<CutPoint> Nodes;
        public Dictionary<CutGridKey, List<int>> Grid;
        public int Added;

        // V2 Source: src/core/cut/offset_and_paths.py:445-452 (_NodeIndex.__init__)
        public CutNodeIndex(IList<CutPoint> initialNodes, double tol, double cell)
        {
            Tol = tol;
            Cell = cell;
            Nodes = new List<CutPoint>();
            Grid = new Dictionary<CutGridKey, List<int>>();
            Added = 0;
            if (initialNodes != null)
            {
                for (int i = 0; i < initialNodes.Count; i++)
                {
                    Insert(initialNodes[i]);
                }
            }
        }

        public CutNodeIndex(IList<CutPoint> initialNodes)
            : this(initialNodes, 1e-4, 1e-3)
        {
        }

        // V2 Source: src/core/cut/offset_and_paths.py:454-456 (_NodeIndex._cell_key)
        private CutGridKey CellKey(CutPoint p)
        {
            return new CutGridKey(
                (int)Math.Floor(p.X / Cell),
                (int)Math.Floor(p.Y / Cell));
        }

        // V2 Source: src/core/cut/offset_and_paths.py:458-462 (_NodeIndex._insert)
        private int Insert(CutPoint p)
        {
            int idx = Nodes.Count;
            Nodes.Add(new CutPoint(p.X, p.Y));
            CutGridKey key = CellKey(p);
            List<int> bucket;
            if (!Grid.TryGetValue(key, out bucket))
            {
                bucket = new List<int>();
                Grid[key] = bucket;
            }
            bucket.Add(idx);
            return idx;
        }

        // V2 Source: src/core/cut/offset_and_paths.py:464-476 (_NodeIndex.get_or_add)
        public int GetOrAdd(CutPoint p)
        {
            CutGridKey g = CellKey(p);
            double tol2 = Tol * Tol;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    CutGridKey neighbor = new CutGridKey(g.X + dx, g.Y + dy);
                    List<int> bucket;
                    if (!Grid.TryGetValue(neighbor, out bucket))
                    {
                        continue;
                    }
                    for (int i = 0; i < bucket.Count; i++)
                    {
                        int idx = bucket[i];
                        CutPoint q = Nodes[idx];
                        double ddx = p.X - q.X;
                        double ddy = p.Y - q.Y;
                        if (ddx * ddx + ddy * ddy <= tol2)
                        {
                            return idx;
                        }
                    }
                }
            }
            Added += 1;
            return Insert(p);
        }
    }
}
