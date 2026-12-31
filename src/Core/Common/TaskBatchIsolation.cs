using System;
using System.Collections.Generic;

namespace PureCS.Core.Common
{
    public struct Bounds2D
    {
        public double MinX;
        public double MinY;
        public double MaxX;
        public double MaxY;

        public Bounds2D(double minX, double minY, double maxX, double maxY)
        {
            if (minX <= maxX)
            {
                MinX = minX;
                MaxX = maxX;
            }
            else
            {
                MinX = maxX;
                MaxX = minX;
            }
            if (minY <= maxY)
            {
                MinY = minY;
                MaxY = maxY;
            }
            else
            {
                MinY = maxY;
                MaxY = minY;
            }
        }

        public static Bounds2D Union(Bounds2D a, Bounds2D b)
        {
            return new Bounds2D(
                Math.Min(a.MinX, b.MinX),
                Math.Min(a.MinY, b.MinY),
                Math.Max(a.MaxX, b.MaxX),
                Math.Max(a.MaxY, b.MaxY));
        }

        public bool Intersects(Bounds2D other, double pad)
        {
            double p = pad > 0.0 ? pad : 0.0;
            return (MaxX + p >= other.MinX) &&
                (other.MaxX + p >= MinX) &&
                (MaxY + p >= other.MinY) &&
                (other.MaxY + p >= MinY);
        }
    }

    public sealed class TaskLayerConfig
    {
        public string CleanLayer;
        public string CleanOutputLayer;
        public string InsetLayer;
        public string CutLayer;
        public string AlignLayer;
        public string LayoutLayer;
        public string FrameLayer;
        public string DimensionLayer;

        public TaskLayerConfig()
        {
            CleanLayer = "";
            CleanOutputLayer = "";
            InsetLayer = "";
            CutLayer = "";
            AlignLayer = "";
            LayoutLayer = "";
            FrameLayer = "";
            DimensionLayer = "";
        }
    }

    public struct DimSignature
    {
        public string Kind;
        public double X1;
        public double Y1;
        public double X2;
        public double Y2;
        public double LocX;
        public double LocY;
        public bool HasAltLoc;
        public double AltLocX;
        public double AltLocY;
    }

    /// <summary>
    /// Pure C# 2.0 cross-task layer isolation and batch conflict-prevention helpers.
    /// Zero AutoCAD dependency; shared by all 8 CAD task cards.
    /// </summary>
    public static class TaskBatchIsolation
    {
        public static List<string> BuildCrossTaskExcludedLayers(
            string taskKey,
            TaskLayerConfig cfg,
            IList<string> userExcluded)
        {
            List<string> result = new List<string>();
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            if (userExcluded != null)
            {
                for (int i = 0; i < userExcluded.Count; i++)
                {
                    AddUniqueLayer(result, seen, userExcluded[i]);
                }
            }

            if (cfg == null)
            {
                return result;
            }

            string key = (taskKey ?? "").Trim().ToUpperInvariant();
            Dictionary<string, bool> protectedLayers =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            protectedLayers["0"] = true;
            if (key == "QG")
            {
                AddProtectedLayer(protectedLayers, cfg.InsetLayer);
            }
            else if (key == "DQ")
            {
                AddProtectedLayer(protectedLayers, cfg.InsetLayer);
                AddProtectedLayer(protectedLayers, cfg.CutLayer);
            }
            else if (key == "PB")
            {
                AddProtectedLayer(protectedLayers, cfg.AlignLayer);
                AddProtectedLayer(protectedLayers, cfg.InsetLayer);
                AddProtectedLayer(protectedLayers, cfg.CutLayer);
                AddProtectedLayer(protectedLayers, cfg.CleanOutputLayer);
            }
            else if (key == "JT")
            {
                AddProtectedLayer(protectedLayers, cfg.CleanOutputLayer);
            }

            if (key == "BH" || key == "NS" || key == "QG" || key == "DQ" || key == "QC")
            {
                AddAutoExcludedLayer(result, seen, protectedLayers, cfg.DimensionLayer);
                AddAutoExcludedLayer(result, seen, protectedLayers, cfg.LayoutLayer);
                AddAutoExcludedLayer(result, seen, protectedLayers, cfg.FrameLayer);
            }
            else if (key == "PB")
            {
                // Never exclude AlignLayer, InsetLayer, CutLayer, or CleanOutputLayer.
                AddAutoExcludedLayer(result, seen, protectedLayers, cfg.DimensionLayer);
            }
            else if (key == "JT")
            {
                AddAutoExcludedLayer(result, seen, protectedLayers, cfg.DimensionLayer);
                AddAutoExcludedLayer(result, seen, protectedLayers, cfg.LayoutLayer);
                AddAutoExcludedLayer(result, seen, protectedLayers, cfg.FrameLayer);
                AddAutoExcludedLayer(result, seen, protectedLayers, cfg.AlignLayer);
            }
            // "BZ": keep only userExcluded; never exclude upstream geometry/layout layers.

            return result;
        }

        public static bool ShouldKeepLayoutScanText(
            string handle,
            Bounds2D? textBounds,
            Bounds2D? selectionBounds,
            IDictionary<string, bool> pickedTextHandles,
            double padWithPicked,
            double padWithoutPicked)
        {
            if (!selectionBounds.HasValue)
            {
                return true;
            }

            bool hasPicked = pickedTextHandles != null && pickedTextHandles.Count > 0;
            if (hasPicked)
            {
                if (ContainsHandleIgnoreCase(pickedTextHandles, handle))
                {
                    return true;
                }
                if (textBounds.HasValue &&
                    selectionBounds.Value.Intersects(textBounds.Value, padWithPicked))
                {
                    return true;
                }
                return false;
            }

            if (!textBounds.HasValue)
            {
                return true;
            }
            return selectionBounds.Value.Intersects(textBounds.Value, padWithoutPicked);
        }

        public static bool ShouldProtectDimensionInScope(
            Bounds2D? scopeBounds,
            Bounds2D? dimBounds,
            double padding)
        {
            if (!scopeBounds.HasValue)
            {
                return true;
            }
            if (!dimBounds.HasValue)
            {
                return true;
            }
            double pad = padding > 0.0 ? padding : 200.0;
            return scopeBounds.Value.Intersects(dimBounds.Value, pad);
        }

        public static bool IsDuplicateDimension(
            DimSignature candidate,
            IList<DimSignature> existing,
            double pointTol,
            double lineTol)
        {
            if (existing == null || existing.Count == 0)
            {
                return false;
            }
            string candKind = (candidate.Kind ?? "").Trim().ToLowerInvariant();
            if (candKind.Length == 0)
            {
                return false;
            }
            double pTol = pointTol >= 0.0 ? pointTol : 0.0;
            double lTol = lineTol >= 0.0 ? lineTol : 0.0;

            for (int i = 0; i < existing.Count; i++)
            {
                DimSignature item = existing[i];
                string itemKind = (item.Kind ?? "").Trim().ToLowerInvariant();
                if (!string.Equals(candKind, itemKind, StringComparison.Ordinal))
                {
                    continue;
                }

                if (candKind == "diameter")
                {
                    double ccx = (candidate.X1 + candidate.X2) * 0.5;
                    double ccy = (candidate.Y1 + candidate.Y2) * 0.5;
                    double icx = (item.X1 + item.X2) * 0.5;
                    double icy = (item.Y1 + item.Y2) * 0.5;
                    double candDia = Dist(candidate.X1, candidate.Y1, candidate.X2, candidate.Y2);
                    double itemDia = Dist(item.X1, item.Y1, item.X2, item.Y2);
                    if (Dist(ccx, ccy, icx, icy) <= pTol &&
                        Math.Abs(candDia - itemDia) <= pTol * 2.0)
                    {
                        return true;
                    }
                    continue;
                }

                bool sameOrder =
                    Dist(candidate.X1, candidate.Y1, item.X1, item.Y1) <= pTol &&
                    Dist(candidate.X2, candidate.Y2, item.X2, item.Y2) <= pTol;
                bool reverseOrder =
                    Dist(candidate.X1, candidate.Y1, item.X2, item.Y2) <= pTol &&
                    Dist(candidate.X2, candidate.Y2, item.X1, item.Y1) <= pTol;
                if (!sameOrder && !reverseOrder)
                {
                    continue;
                }

                if (candKind == "horizontal")
                {
                    if (MatchesAxisLoc(candidate.LocY, candidate.HasAltLoc, candidate.AltLocY,
                        item.LocY, item.HasAltLoc, item.AltLocY, lTol))
                    {
                        return true;
                    }
                }
                else if (candKind == "vertical")
                {
                    if (MatchesAxisLoc(candidate.LocX, candidate.HasAltLoc, candidate.AltLocX,
                        item.LocX, item.HasAltLoc, item.AltLocX, lTol))
                    {
                        return true;
                    }
                }
                else if (candKind == "aligned")
                {
                    double dx = item.X2 - item.X1;
                    double dy = item.Y2 - item.Y1;
                    double len = Math.Sqrt(dx * dx + dy * dy);
                    if (MatchesAlignedLoc(candidate, item, dx, dy, len, lTol))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public static bool ShouldKeepCutLineForContours(
            string cutHandle,
            string referenceHandle,
            Bounds2D? cutBounds,
            IList<Bounds2D> contourBoxes,
            double margin)
        {
            if (contourBoxes == null || contourBoxes.Count == 0)
            {
                return true;
            }
            string refNorm = (referenceHandle ?? "").Trim().ToUpperInvariant();
            string cutNorm = (cutHandle ?? "").Trim().ToUpperInvariant();
            if (refNorm.Length > 0 &&
                string.Equals(cutNorm, refNorm, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (!cutBounds.HasValue)
            {
                return true;
            }
            double pad = margin > 0.0 ? margin : 200.0;
            for (int i = 0; i < contourBoxes.Count; i++)
            {
                if (contourBoxes[i].Intersects(cutBounds.Value, pad))
                {
                    return true;
                }
            }
            return false;
        }

        public static void ComputePostCleanupLayerState(
            bool existedBefore,
            bool wasOff,
            bool wasFrozen,
            out bool finalOff,
            out bool finalFrozen,
            out bool finalLocked)
        {
            finalLocked = true;
            if (!existedBefore)
            {
                finalOff = false;
                finalFrozen = false;
            }
            else
            {
                finalOff = wasOff;
                finalFrozen = wasFrozen;
            }
        }

        private static void AddUniqueLayer(
            List<string> target,
            Dictionary<string, bool> seen,
            string rawLayer)
        {
            string trimmed = (rawLayer ?? "").Trim();
            if (trimmed.Length == 0 || seen.ContainsKey(trimmed))
            {
                return;
            }
            seen[trimmed] = true;
            target.Add(trimmed);
        }

        private static void AddProtectedLayer(
            Dictionary<string, bool> protectedLayers,
            string rawLayer)
        {
            string trimmed = (rawLayer ?? "").Trim();
            if (trimmed.Length > 0)
            {
                protectedLayers[trimmed] = true;
            }
        }

        private static void AddAutoExcludedLayer(
            List<string> target,
            Dictionary<string, bool> seen,
            Dictionary<string, bool> protectedLayers,
            string rawLayer)
        {
            string trimmed = (rawLayer ?? "").Trim();
            if (trimmed.Length == 0 || seen.ContainsKey(trimmed))
            {
                return;
            }
            if (protectedLayers != null && protectedLayers.ContainsKey(trimmed))
            {
                return;
            }
            seen[trimmed] = true;
            target.Add(trimmed);
        }

        private static bool ContainsHandleIgnoreCase(
            IDictionary<string, bool> set,
            string rawHandle)
        {
            string norm = (rawHandle ?? "").Trim().ToUpperInvariant();
            if (norm.Length == 0 || set == null)
            {
                return false;
            }
            bool flag;
            if (set.TryGetValue(norm, out flag) && flag)
            {
                return true;
            }
            foreach (KeyValuePair<string, bool> kv in set)
            {
                if (!kv.Value)
                {
                    continue;
                }
                string k = (kv.Key ?? "").Trim().ToUpperInvariant();
                if (k.Length > 0 && string.Equals(k, norm, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool MatchesAxisLoc(
            double cPrimary, bool cHasAlt, double cAlt,
            double iPrimary, bool iHasAlt, double iAlt,
            double tol)
        {
            if (Math.Abs(cPrimary - iPrimary) <= tol)
            {
                return true;
            }
            if (iHasAlt && Math.Abs(cPrimary - iAlt) <= tol)
            {
                return true;
            }
            if (cHasAlt && Math.Abs(cAlt - iPrimary) <= tol)
            {
                return true;
            }
            if (cHasAlt && iHasAlt && Math.Abs(cAlt - iAlt) <= tol)
            {
                return true;
            }
            return false;
        }

        private static bool MatchesAlignedPair(
            double cx, double cy, double ix, double iy,
            double dx, double dy, double len, double tol)
        {
            if (Dist(cx, cy, ix, iy) <= tol)
            {
                return true;
            }
            if (len > 1e-9)
            {
                double perp = Math.Abs((cx - ix) * dy - (cy - iy) * dx) / len;
                if (perp <= tol)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool MatchesAlignedLoc(
            DimSignature cand, DimSignature item,
            double dx, double dy, double len, double tol)
        {
            if (MatchesAlignedPair(cand.LocX, cand.LocY, item.LocX, item.LocY, dx, dy, len, tol))
            {
                return true;
            }
            if (item.HasAltLoc &&
                MatchesAlignedPair(cand.LocX, cand.LocY, item.AltLocX, item.AltLocY, dx, dy, len, tol))
            {
                return true;
            }
            if (cand.HasAltLoc &&
                MatchesAlignedPair(cand.AltLocX, cand.AltLocY, item.LocX, item.LocY, dx, dy, len, tol))
            {
                return true;
            }
            if (cand.HasAltLoc && item.HasAltLoc &&
                MatchesAlignedPair(cand.AltLocX, cand.AltLocY, item.AltLocX, item.AltLocY, dx, dy, len, tol))
            {
                return true;
            }
            return false;
        }

        private static double Dist(double x1, double y1, double x2, double y2)
        {
            double dx = x1 - x2;
            double dy = y1 - y2;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
