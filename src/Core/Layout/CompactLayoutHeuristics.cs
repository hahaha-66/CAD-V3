using System;
using System.Collections.Generic;
using System.Diagnostics;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    internal static class CompactLayoutHeuristics
    {
        internal delegate bool EvaluateBaseCallback(
            int candidateBase, double maxAllowedX, out double needX);

        private const double WASTE_TIE_EPS = 25.0;
        private const double X_NEAR_TOL = 0.15;
        private const double X_TIE_EPS = 0.01;
        private const double ORTHO_TOL_RAD = 2.0 * Math.PI / 180.0;
        private const double OBB_MIN_GAIN_RATIO = 0.92;
        private const double TAIL_AREA_FILL_RATIO = 0.92;
        private const int MAX_REFINE_SEEDS = 3;
        private const int MAX_EXTRA_POCKET_PROBES = 16;

        public static double EstimateFrontierWasteDelta(
            BoardState board, LayoutPiece piece, PlacementSpot spot)
        {
            if (board == null || board.Frontier == null || piece == null ||
                spot == null || piece.Profile == null)
            {
                return 0.0;
            }
            List<double> frontier = board.Frontier;
            int frontierCount = frontier.Count;
            if (frontierCount == 0)
            {
                return 0.0;
            }
            double step = (board.Step.HasValue && board.Step.Value > ProfileAndFrontier.EPS)
                ? board.Step.Value
                : ProfileAndFrontier.PROFILE_STEP;
            PieceProfile profile = piece.Profile;
            double frontDeltaArea = 0.0;
            double pieceArea = 0.0;
            int baseBand = spot.BaseBand;
            double spotX = spot.X;

            if (profile.HasMulti && profile.BandsMulti != null && profile.BandsMulti.Count > 0)
            {
                List<BandMulti> multi = profile.BandsMulti;
                for (int i = 0; i < multi.Count; i++)
                {
                    BandMulti bm = multi[i];
                    int b = baseBand + bm.Index;
                    if (b < 0 || b >= frontierCount) continue;
                    List<Span2D> segs = bm.Segments;
                    if (segs == null || segs.Count == 0) continue;
                    double oldFront = frontier[b] < 0.0 ? 0.0 : frontier[b];
                    double pieceRight = spotX + segs[segs.Count - 1].End;
                    double newFront = pieceRight > oldFront ? pieceRight : oldFront;
                    frontDeltaArea += (newFront - oldFront) * step;
                    for (int s = 0; s < segs.Count; s++)
                    {
                        double spanW = segs[s].End - segs[s].Start;
                        if (spanW > 0.0) pieceArea += spanW * step;
                    }
                }
            }
            else if (profile.BandsFull != null && profile.BandsFull.Count > 0)
            {
                List<BandFull> full = profile.BandsFull;
                for (int i = 0; i < full.Count; i++)
                {
                    BandFull bf = full[i];
                    int b = baseBand + bf.Index;
                    if (b < 0 || b >= frontierCount) continue;
                    double oldFront = frontier[b] < 0.0 ? 0.0 : frontier[b];
                    double pieceRight = spotX + bf.Right;
                    double newFront = pieceRight > oldFront ? pieceRight : oldFront;
                    frontDeltaArea += (newFront - oldFront) * step;
                    double spanW = bf.Right - bf.Left;
                    if (spanW > 0.0) pieceArea += spanW * step;
                }
            }
            else if (profile.Left != null && profile.Right != null)
            {
                int count = Math.Min(profile.Left.Count, profile.Right.Count);
                for (int i = 0; i < count; i++)
                {
                    double? lVal = profile.Left[i];
                    double? rVal = profile.Right[i];
                    if (!lVal.HasValue || !rVal.HasValue) continue;
                    int b = baseBand + i;
                    if (b < 0 || b >= frontierCount) continue;
                    double oldFront = frontier[b] < 0.0 ? 0.0 : frontier[b];
                    double pieceRight = spotX + rVal.Value;
                    double newFront = pieceRight > oldFront ? pieceRight : oldFront;
                    frontDeltaArea += (newFront - oldFront) * step;
                    double spanW = rVal.Value - lVal.Value;
                    if (spanW > 0.0) pieceArea += spanW * step;
                }
            }
            return frontDeltaArea - pieceArea;
        }

        private static bool ConsiderCandidateSpot(
            BoardState board, LayoutPiece piece, int candBase, double needX,
            ref PlacementSpot best, ref double bestWaste, out bool strictlyBetterX)
        {
            strictlyBetterX = false;
            if (needX < best.X - ProfileAndFrontier.EPS)
            {
                PlacementSpot candSpot = new PlacementSpot(needX, candBase);
                best = candSpot;
                bestWaste = EstimateFrontierWasteDelta(board, piece, candSpot);
                strictlyBetterX = true;
                return true;
            }
            if (Math.Abs(needX - best.X) <= X_NEAR_TOL)
            {
                PlacementSpot candSpot = new PlacementSpot(needX, candBase);
                double candWaste = EstimateFrontierWasteDelta(board, piece, candSpot);
                if (candWaste < bestWaste - WASTE_TIE_EPS ||
                    (Math.Abs(candWaste - bestWaste) <= WASTE_TIE_EPS && needX < best.X - X_TIE_EPS))
                {
                    best = candSpot;
                    bestWaste = candWaste;
                    return true;
                }
            }
            return false;
        }

        public static PlacementSpot RefineBestPlacement(
            BoardState board, LayoutPiece piece, LayoutOptions options,
            double minX, int maxBase, List<int> seedBases,
            PlacementSpot currentBest, Dictionary<int, bool> triedBases,
            EvaluateBaseCallback evalBase)
        {
            if (currentBest == null || evalBase == null || maxBase < 0)
            {
                return currentBest;
            }
            Dictionary<int, bool> tried = triedBases != null
                ? triedBases
                : new Dictionary<int, bool>();
            PlacementSpot best = currentBest;
            double bestWaste = EstimateFrontierWasteDelta(board, piece, best);

            List<int> seeds = new List<int>();
            if (currentBest.BaseBand >= 0 && currentBest.BaseBand <= maxBase)
            {
                seeds.Add(currentBest.BaseBand);
                tried[currentBest.BaseBand] = true;
            }
            if (seedBases != null)
            {
                for (int i = 0; i < seedBases.Count && seeds.Count < MAX_REFINE_SEEDS; i++)
                {
                    int s = seedBases[i];
                    if (s >= 0 && s <= maxBase && !seeds.Contains(s))
                    {
                        seeds.Add(s);
                        tried[s] = true;
                    }
                }
            }

            int[] steps = new int[] { 16, 8, 4, 2, 1 };
            for (int si = 0; si < seeds.Count; si++)
            {
                int cur = seeds[si];
                for (int stepIdx = 0; stepIdx < steps.Length; stepIdx++)
                {
                    int d = steps[stepIdx];
                    for (int dirIdx = 0; dirIdx < 2; dirIdx++)
                    {
                        int dir = dirIdx == 0 ? -1 : 1;
                        int cand = cur + dir * d;
                        if (cand < 0 || cand > maxBase || tried.ContainsKey(cand)) continue;
                        tried[cand] = true;
                        double needX;
                        if (!evalBase(cand, best.X + X_NEAR_TOL, out needX)) continue;
                        bool strictlyBetterX;
                        if (!ConsiderCandidateSpot(board, piece, cand, needX,
                                ref best, ref bestWaste, out strictlyBetterX))
                        {
                            continue;
                        }
                        cur = cand;
                        if (strictlyBetterX)
                        {
                            for (int extra = 0; extra < 4; extra++)
                            {
                                int nextCand = cur + dir * d;
                                if (nextCand < 0 || nextCand > maxBase || tried.ContainsKey(nextCand)) break;
                                tried[nextCand] = true;
                                double nextNeedX;
                                if (!evalBase(nextCand, best.X + X_NEAR_TOL, out nextNeedX)) break;
                                bool nextStrict;
                                if (ConsiderCandidateSpot(board, piece, nextCand, nextNeedX,
                                        ref best, ref bestWaste, out nextStrict))
                                {
                                    cur = nextCand;
                                }
                                if (!nextStrict) break;
                            }
                        }
                    }
                }
            }

            if (board != null && (board.HasPockets ?? false) &&
                board.StepBands != null && board.StepBands.Count >= 2 &&
                best.X > minX + 1.0)
            {
                int halfLast = (piece != null && piece.Profile != null && piece.Profile.LastBand >= 0)
                    ? (piece.Profile.LastBand / 2)
                    : 0;
                int extraProbes = 0;
                List<int> stepBands = board.StepBands;
                for (int i = 0; i < stepBands.Count - 1 && extraProbes < MAX_EXTRA_POCKET_PROBES; i++)
                {
                    int mid = (stepBands[i] + stepBands[i + 1]) / 2;
                    for (int k = 0; k < 2 && extraProbes < MAX_EXTRA_POCKET_PROBES; k++)
                    {
                        int cand = k == 0 ? mid : (mid - halfLast);
                        if (cand < 0 || cand > maxBase || tried.ContainsKey(cand)) continue;
                        tried[cand] = true;
                        extraProbes += 1;
                        double needX;
                        if (!evalBase(cand, best.X + X_NEAR_TOL, out needX)) continue;
                        bool dummyStrict;
                        ConsiderCandidateSpot(board, piece, cand, needX,
                            ref best, ref bestWaste, out dummyStrict);
                    }
                }
            }
            return best;
        }

        private static double NormalizeAngle(double angle)
        {
            double twoPi = Math.PI * 2.0;
            double result = angle % twoPi;
            if (result < 0.0) result += twoPi;
            if (result >= twoPi) result -= twoPi;
            return result;
        }

        public static List<double> ComputeStraightObbDeltas(
            LayoutPiece piece, Dictionary<string, List<Point2D>> vertices,
            double innerW, double innerH)
        {
            List<double> result = new List<double>();
            if (piece == null || piece.Members == null || piece.Members.Count == 0 ||
                vertices == null || vertices.Count == 0)
            {
                return result;
            }
            List<List<Point2D>> pointSets;
            try
            {
                pointSets = SpatialAndGeometry.MemberPointSets(piece.Members, vertices, 0.15);
            }
            catch (ArgumentException ex) { Debug.WriteLine("OBB MemberPointSets: " + ex.Message); return result; }
            catch (KeyNotFoundException ex) { Debug.WriteLine("OBB MemberPointSets: " + ex.Message); return result; }
            catch (IndexOutOfRangeException ex) { Debug.WriteLine("OBB MemberPointSets: " + ex.Message); return result; }
            catch (ArithmeticException ex) { Debug.WriteLine("OBB MemberPointSets: " + ex.Message); return result; }
            catch (InvalidOperationException ex) { Debug.WriteLine("OBB MemberPointSets: " + ex.Message); return result; }

            List<Point2D> allPoints = new List<Point2D>();
            for (int si = 0; si < pointSets.Count; si++)
            {
                List<Point2D> pts = pointSets[si];
                if (pts == null) continue;
                for (int pi = 0; pi < pts.Count; pi++) allPoints.Add(pts[pi]);
            }
            if (allPoints.Count < 3) return result;

            MinimumAreaRectangleResult obb = SpatialAndGeometry.MinimumAreaRectangle(allPoints);
            double curArea = piece.Width * piece.Height;
            double obbArea = obb.LongSide * obb.ShortSide;
            if (curArea <= ProfileAndFrontier.EPS ||
                obbArea <= ProfileAndFrontier.EPS ||
                obbArea > curArea * OBB_MIN_GAIN_RATIO)
            {
                return result;
            }
            double maxDim = innerW > innerH ? innerW : innerH;
            double minDim = innerW < innerH ? innerW : innerH;
            if (maxDim > 0.0 && minDim > 0.0 &&
                (obb.LongSide > maxDim + ProfileAndFrontier.EPS ||
                 obb.ShortSide > minDim + ProfileAndFrontier.EPS))
            {
                return result;
            }
            double targetAngle = Math.PI * 0.5 - obb.LongAxisAngle;
            double baseDelta = NormalizeAngle(targetAngle - piece.RotationAngle);
            double minDist = Math.Abs(baseDelta);
            double[] refs = new double[] { Math.PI * 0.5, Math.PI, Math.PI * 1.5, Math.PI * 2.0 };
            for (int i = 0; i < refs.Length; i++)
            {
                double dist = Math.Abs(baseDelta - refs[i]);
                if (dist < minDist) minDist = dist;
            }
            if (minDist <= ORTHO_TOL_RAD) return result;

            result.Add(baseDelta);
            result.Add(NormalizeAngle(baseDelta + Math.PI));
            result.Add(NormalizeAngle(baseDelta + Math.PI * 0.5));
            result.Add(NormalizeAngle(baseDelta + Math.PI * 1.5));
            return result;
        }

        private static double GetProfileArea(LayoutPiece piece)
        {
            if (piece == null) return 0.0;
            if (piece.Profile != null && piece.Profile.ProfileArea.HasValue)
            {
                return piece.Profile.ProfileArea.Value;
            }
            return piece.Width * piece.Height;
        }

        public static int CompareConcavityFirst(LayoutPiece a, LayoutPiece b)
        {
            if (object.ReferenceEquals(a, b)) return 0;
            if (a == null) return 1;
            if (b == null) return -1;
            int ra = PackingStrategy._piece_has_real_label(a) ? 0 : 1;
            int rb = PackingStrategy._piece_has_real_label(b) ? 0 : 1;
            int compare = ra.CompareTo(rb);
            if (compare != 0) return compare;

            double areaA = GetProfileArea(a);
            double areaB = GetProfileArea(b);
            double concA = Math.Max(0.0, a.Width * a.Height - areaA);
            double concB = Math.Max(0.0, b.Width * b.Height - areaB);
            compare = Math.Round(concB / 10.0, 0, MidpointRounding.ToEven)
                .CompareTo(Math.Round(concA / 10.0, 0, MidpointRounding.ToEven));
            if (compare != 0) return compare;

            compare = Math.Round(areaB, 0, MidpointRounding.ToEven)
                .CompareTo(Math.Round(areaA, 0, MidpointRounding.ToEven));
            if (compare != 0) return compare;

            compare = Math.Round(b.Height, 1, MidpointRounding.ToEven)
                .CompareTo(Math.Round(a.Height, 1, MidpointRounding.ToEven));
            if (compare != 0) return compare;

            compare = Math.Round(b.Width, 1, MidpointRounding.ToEven)
                .CompareTo(Math.Round(a.Width, 1, MidpointRounding.ToEven));
            if (compare != 0) return compare;

            return DeviationAndRotation.NaturalLabelKeyFor(a.Label ?? "")
                .CompareTo(DeviationAndRotation.NaturalLabelKeyFor(b.Label ?? ""));
        }

        public static bool CanAttemptTailMergeByArea(
            IList<BoardState> boards, int takeCount,
            double innerW, double innerH, double legacyWidthRatio)
        {
            if (boards == null || boards.Count < takeCount || takeCount < 2)
            {
                return false;
            }
            BoardState lastBoard = boards[boards.Count - 1];
            double lastUsed = 0.0;
            if (lastBoard != null)
            {
                if (lastBoard.UsedWidth.HasValue) lastUsed = lastBoard.UsedWidth.Value;
                else if (lastBoard.LiveUsedWidth.HasValue) lastUsed = lastBoard.LiveUsedWidth.Value;
            }
            if (lastUsed <= innerW * legacyWidthRatio) return true;

            double sumProfileArea = 0.0;
            int startIndex = boards.Count - takeCount;
            for (int i = startIndex; i < boards.Count; i++)
            {
                BoardState board = boards[i];
                if (board == null || board.Items == null) continue;
                for (int j = 0; j < board.Items.Count; j++)
                {
                    BoardItem item = board.Items[j];
                    if (item != null) sumProfileArea += GetProfileArea(item);
                }
            }
            int targetBoards = takeCount - 1;
            return sumProfileArea <= (double)targetBoards * innerW * innerH * TAIL_AREA_FILL_RATIO;
        }
    }
}
