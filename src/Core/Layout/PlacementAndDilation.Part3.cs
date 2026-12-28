using System;
using System.Collections.Generic;

namespace PureCS.Core.Layout
{
    public static partial class PlacementAndDilation
    {

        // V2 Source: src/core/layout/placement_and_dilation.py:374-502 (_slope_pruned_envelopes)
        public static void _slope_pruned_envelopes(
            IList<double> left,
            IList<double> right,
            int kPad,
            IList<DilationStep> stepTable,
            double r0,
            out List<double> lo,
            out List<double> hi)
        {
            const double INF = 1.0e30;
            const double NINF = -1.0e30;
            int count = left.Count;
            if (count > 0 &&
                left[0] != INF && right[0] != NINF)
            {
                double baseLo = left[0];
                double baseHi = right[0];
                bool constant = true;
                for (int index = 1; index < count; index++)
                {
                    if (left[index] != baseLo ||
                        right[index] != baseHi)
                    {
                        constant = false;
                        break;
                    }
                }
                if (constant)
                {
                    double?[] requiredByDistance =
                        new double?[kPad + 1];
                    requiredByDistance[0] = r0;
                    for (int index = 0;
                         index < stepTable.Count;
                         index++)
                    {
                        DilationStep step = stepTable[index];
                        if (step.Distance >= 0 &&
                            step.Distance <= kPad)
                        {
                            requiredByDistance[step.Distance] =
                                step.Required;
                        }
                    }
                    lo = new List<double>();
                    hi = new List<double>();
                    int total = count + 2 * kPad;
                    for (int index = 0; index < total; index++)
                    {
                        lo.Add(INF);
                        hi.Add(NINF);
                    }
                    for (int pos = 0; pos < kPad; pos++)
                    {
                        int distance = kPad - pos;
                        if (distance >= 0 &&
                            distance < requiredByDistance.Length &&
                            requiredByDistance[distance].HasValue)
                        {
                            double required =
                                requiredByDistance[distance].Value;
                            lo[pos] = baseLo - required;
                            hi[pos] = baseHi + required;
                        }
                    }
                    for (int pos = kPad;
                         pos < kPad + count;
                         pos++)
                    {
                        lo[pos] = baseLo - r0;
                        hi[pos] = baseHi + r0;
                    }
                    for (int pos = kPad + count;
                         pos < count + 2 * kPad;
                         pos++)
                    {
                        int distance =
                            pos - (kPad + count - 1);
                        if (distance >= 0 &&
                            distance < requiredByDistance.Length &&
                            requiredByDistance[distance].HasValue)
                        {
                            double required =
                                requiredByDistance[distance].Value;
                            lo[pos] = baseLo - required;
                            hi[pos] = baseHi + required;
                        }
                    }
                    return;
                }
            }
            lo = new List<double>();
            hi = new List<double>();
            for (int index = 0; index < kPad; index++)
            {
                lo.Add(INF);
                hi.Add(NINF);
            }
            for (int index = 0; index < count; index++)
            {
                lo.Add(left[index] - r0);
                hi.Add(right[index] + r0);
            }
            for (int index = 0; index < kPad; index++)
            {
                lo.Add(INF);
                hi.Add(NINF);
            }
            if (count == 0 || stepTable.Count == 0)
            {
                return;
            }
            for (int tableIndex = 0;
                 tableIndex < stepTable.Count;
                 tableIndex++)
            {
                DilationStep step = stepTable[tableIndex];
                int distance = step.Distance;
                double required = step.Required;
                int limit = distance < count ? distance : count;
                int topPos = kPad - distance;
                for (int source = 0; source < limit; source++)
                {
                    int pos = topPos + source;
                    double value = left[source] - required;
                    if (value < lo[pos])
                    {
                        lo[pos] = value;
                    }
                    value = right[source] + required;
                    if (value > hi[pos])
                    {
                        hi[pos] = value;
                    }
                }
                int bottomPos = kPad + distance;
                for (int source = count - limit;
                     source < count;
                     source++)
                {
                    int pos = bottomPos + source;
                    double value = left[source] - required;
                    if (value < lo[pos])
                    {
                        lo[pos] = value;
                    }
                    value = right[source] + required;
                    if (value > hi[pos])
                    {
                        hi[pos] = value;
                    }
                }
            }
            if (count == 1)
            {
                return;
            }
            List<double> leftDiff = new List<double>();
            List<double> rightDiff = new List<double>();
            for (int index = 0; index < count - 1; index++)
            {
                leftDiff.Add(left[index + 1] - left[index]);
                rightDiff.Add(right[index + 1] - right[index]);
            }
            int diffCount = count - 1;
            int blockSize = 32;
            for (int start = 0; start < count; start += blockSize)
            {
                int end = start + blockSize;
                if (end > count)
                {
                    end = count;
                }
                int backStart = start - kPad;
                if (backStart < 0)
                {
                    backStart = 0;
                }
                int backEnd = end - 1;
                int forwardStart = start;
                int forwardEnd = end - 1 + kPad;
                if (forwardEnd > diffCount)
                {
                    forwardEnd = diffCount;
                }
                if (backStart < backEnd)
                {
                    double maxUpLeft = leftDiff[backStart];
                    for (int index = backStart + 1;
                         index < backEnd;
                         index++)
                    {
                        if (leftDiff[index] > maxUpLeft)
                        {
                            maxUpLeft = leftDiff[index];
                        }
                    }
                    for (int tableIndex = 0;
                         tableIndex < stepTable.Count;
                         tableIndex++)
                    {
                        DilationStep step =
                            stepTable[tableIndex];
                        if (maxUpLeft <= step.Drop)
                        {
                            break;
                        }
                        int distance = step.Distance;
                        double required = step.Required;
                        int sourceStart =
                            start >= distance ? start : distance;
                        for (int source = sourceStart;
                             source < end;
                             source++)
                        {
                            double value =
                                left[source - distance] - required;
                            int pos = kPad + source;
                            if (value < lo[pos])
                            {
                                lo[pos] = value;
                            }
                        }
                    }
                }
                if (forwardStart < forwardEnd)
                {
                    double minDownLeft = leftDiff[forwardStart];
                    for (int index = forwardStart + 1;
                         index < forwardEnd;
                         index++)
                    {
                        if (leftDiff[index] < minDownLeft)
                        {
                            minDownLeft = leftDiff[index];
                        }
                    }
                    double maxDownLeft = -minDownLeft;
                    for (int tableIndex = 0;
                         tableIndex < stepTable.Count;
                         tableIndex++)
                    {
                        DilationStep step =
                            stepTable[tableIndex];
                        if (maxDownLeft <= step.Drop)
                        {
                            break;
                        }
                        int distance = step.Distance;
                        double required = step.Required;
                        int sourceEnd = end <= count - distance
                            ? end
                            : count - distance;
                        for (int source = start;
                             source < sourceEnd;
                             source++)
                        {
                            double value =
                                left[source + distance] - required;
                            int pos = kPad + source;
                            if (value < lo[pos])
                            {
                                lo[pos] = value;
                            }
                        }
                    }
                }
                if (backStart < backEnd)
                {
                    double minDownRight =
                        rightDiff[backStart];
                    for (int index = backStart + 1;
                         index < backEnd;
                         index++)
                    {
                        if (rightDiff[index] < minDownRight)
                        {
                            minDownRight = rightDiff[index];
                        }
                    }
                    double maxDownRight = -minDownRight;
                    for (int tableIndex = 0;
                         tableIndex < stepTable.Count;
                         tableIndex++)
                    {
                        DilationStep step =
                            stepTable[tableIndex];
                        if (maxDownRight <= step.Drop)
                        {
                            break;
                        }
                        int distance = step.Distance;
                        double required = step.Required;
                        int sourceStart =
                            start >= distance ? start : distance;
                        for (int source = sourceStart;
                             source < end;
                             source++)
                        {
                            double value =
                                right[source - distance] + required;
                            int pos = kPad + source;
                            if (value > hi[pos])
                            {
                                hi[pos] = value;
                            }
                        }
                    }
                }
                if (forwardStart < forwardEnd)
                {
                    double maxUpRight =
                        rightDiff[forwardStart];
                    for (int index = forwardStart + 1;
                         index < forwardEnd;
                         index++)
                    {
                        if (rightDiff[index] > maxUpRight)
                        {
                            maxUpRight = rightDiff[index];
                        }
                    }
                    for (int tableIndex = 0;
                         tableIndex < stepTable.Count;
                         tableIndex++)
                    {
                        DilationStep step =
                            stepTable[tableIndex];
                        if (maxUpRight <= step.Drop)
                        {
                            break;
                        }
                        int distance = step.Distance;
                        double required = step.Required;
                        int sourceEnd = end <= count - distance
                            ? end
                            : count - distance;
                        for (int source = start;
                             source < sourceEnd;
                             source++)
                        {
                            double value =
                                right[source + distance] + required;
                            int pos = kPad + source;
                            if (value > hi[pos])
                            {
                                hi[pos] = value;
                            }
                        }
                    }
                }
            }
        }
    }
}
