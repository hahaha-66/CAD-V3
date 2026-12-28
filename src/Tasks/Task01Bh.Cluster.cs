using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using PureCS.Core.Bh;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task01Bh
    {
        private sealed class PeditCandidate
        {
            public ObjectId Id;
            public bool HasEndpoints;
            public BhPoint Start;
            public BhPoint End;
        }

        private const int PeditDirectBatchLimit = 250;
        private const int PeditBinTarget = 120;

        // V2 Source: src/autobh_lisp.py:500-529 (bh:collect-open-ss)
        private static List<string> RunPeditPass(
            Database database,
            string cleanLayer,
            List<string> watchHandles,
            double fuzz)
        {
            List<PeditCandidate> candidates = new List<PeditCandidate>();
            List<string> kept = new List<string>();
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    transaction,
                    database,
                    cleanLayer,
                    null);
                Dictionary<string, bool> seen =
                    new Dictionary<string, bool>(
                        StringComparer.OrdinalIgnoreCase);
                for (int index = 0;
                    index < watchHandles.Count;
                    index++)
                {
                    string handle = watchHandles[index];
                    if (string.IsNullOrEmpty(handle) ||
                        seen.ContainsKey(handle))
                    {
                        continue;
                    }
                    seen[handle] = true;

                    Entity entity = GetEntityByHandle(
                        transaction,
                        database,
                        handle,
                        OpenMode.ForRead);
                    if (entity == null)
                    {
                        continue;
                    }
                    if (layerFilter.IsEntityBlocked(entity))
                    {
                        continue;
                    }
                    if (entity is Line || entity is Arc)
                    {
                        BhPoint lineStart;
                        BhPoint lineEnd;
                        bool hasLineEnds = TryGetEndpoints(
                            entity as Curve,
                            handle,
                            out lineStart,
                            out lineEnd);
                        PeditCandidate item = new PeditCandidate();
                        item.Id = entity.ObjectId;
                        item.HasEndpoints = hasLineEnds;
                        item.Start = lineStart;
                        item.End = lineEnd;
                        candidates.Add(item);
                        kept.Add(handle);
                        continue;
                    }

                    Polyline light = entity as Polyline;
                    Polyline2d old = entity as Polyline2d;
                    if (light == null && old == null)
                    {
                        continue;
                    }
                    if (IsUnsupportedPolyline(entity) ||
                        IsClosedPolyline(entity))
                    {
                        continue;
                    }

                    BhPoint startPoint;
                    BhPoint endPoint;
                    if (!TryGetEndpoints(
                        entity as Curve,
                        handle,
                        out startPoint,
                        out endPoint))
                    {
                        PeditCandidate item = new PeditCandidate();
                        item.Id = entity.ObjectId;
                        item.HasEndpoints = false;
                        candidates.Add(item);
                        kept.Add(handle);
                        continue;
                    }
                    double length = GetCurveLength(
                        entity as Curve,
                        handle);
                    bool effectivelyClosed =
                        Distance2d(startPoint, endPoint) <= 0.05 &&
                        length > 1.0;
                    if (!effectivelyClosed)
                    {
                        PeditCandidate item = new PeditCandidate();
                        item.Id = entity.ObjectId;
                        item.HasEndpoints = true;
                        item.Start = startPoint;
                        item.End = endPoint;
                        candidates.Add(item);
                        kept.Add(handle);
                    }
                }
                transaction.Commit();
            }

            // Mirror V2 autobh_lisp.py (setq kept (cons e kept)) reversal so
            // AutoCAD 2007 PEDIT _M _J sees the exact same selection order.
            kept.Reverse();

            if (candidates.Count <= 1)
            {
                return kept;
            }

            if (candidates.Count <= PeditDirectBatchLimit)
            {
                ObjectId[] ids = new ObjectId[candidates.Count];
                for (int i = 0; i < candidates.Count; i++)
                {
                    ids[i] = candidates[i].Id;
                }
                ExecutePeditJoinBatch(ids, fuzz);
                return kept;
            }

            // AutoCAD 2007's _.PEDIT _M _J scales ~O(N^2.7) AND AutoCAD 2007
            // has a hard limit of 128 live PICKSET selection sets (managed
            // SelectionSet.GetAdsName() via ResultBuffer can pin slots until
            // finalized or freed). Partition large sets into endpoint-proximity
            // connected components at fuzz+0.5 mm in deterministic candidate
            // order, keeping large components intact and bin-packing tiny
            // isolated components up to PeditBinTarget so we stay both fast
            // and safely under the 128 PICKSET ceiling.
            double clusterTol = Math.Max(fuzz, 0.05) + 0.5;
            List<ObjectId[]> batches = BuildProximityBatches(
                candidates,
                clusterTol);
            for (int b = 0; b < batches.Count; b++)
            {
                ObjectId[] batch = batches[b];
                if (batch != null && batch.Length > 1)
                {
                    ExecutePeditJoinBatch(batch, fuzz);
                }
                if ((b + 1) % 16 == 0)
                {
                    ReleasePendingSelectionSets();
                }
            }
            ReleasePendingSelectionSets();
            return kept;
        }

        private static void ReleasePendingSelectionSets()
        {
            // AutoCAD 2007's SelectionSet is not IDisposable and holds a
            // PICKSET slot (hard limit 128) until finalized.
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        private static void ExecutePeditJoinBatch(
            ObjectId[] batchIds,
            double fuzz)
        {
            if (batchIds == null || batchIds.Length <= 1)
            {
                return;
            }
            AcadNativeCmd.ClearPickFirst();
            Autodesk.AutoCAD.EditorInput.SelectionSet selectionSet =
                AcadNativeCmd.CreateSelectionSet(batchIds);
            if (selectionSet == null)
            {
                PluginLog.Warn(
                    "Task01Bh: unable to build PEDIT selection set.");
                return;
            }
            AcadNativeCmd.PeditJoin(selectionSet, fuzz);
            int active = AcadNativeCmd.DrainCommandActive(3);
            if ((active & ~1) != 0)
            {
                PluginLog.Warn(
                    "Task01Bh: CMDACTIVE remained " +
                    active.ToString(CultureInfo.InvariantCulture) +
                    " after PEDIT fuzz=" +
                    fuzz.ToString(
                        "0.####",
                        CultureInfo.InvariantCulture) + ".");
            }
        }

        private static int FindRoot(int[] parent, int x)
        {
            int root = x;
            while (parent[root] != root)
            {
                root = parent[root];
            }
            while (parent[x] != root)
            {
                int next = parent[x];
                parent[x] = root;
                x = next;
            }
            return root;
        }

        private static void UnionSets(int[] parent, int a, int b)
        {
            int ra = FindRoot(parent, a);
            int rb = FindRoot(parent, b);
            if (ra == rb)
            {
                return;
            }
            if (ra < rb)
            {
                parent[rb] = ra;
            }
            else
            {
                parent[ra] = rb;
            }
        }

        private static long PackCellKey(int gx, int gy)
        {
            return (((long)gx) << 32) ^ ((long)gy & 0xFFFFFFFFL);
        }

        private static List<ObjectId[]> BuildProximityBatches(
            List<PeditCandidate> candidates,
            double tol)
        {
            int count = candidates.Count;
            int[] parent = new int[count];
            for (int i = 0; i < count; i++)
            {
                parent[i] = i;
            }

            double cell = Math.Max(1.0, tol);
            double tolSq = tol * tol;
            Dictionary<long, List<int>> grid =
                new Dictionary<long, List<int>>();
            List<BhPoint> pointCoords = new List<BhPoint>(count * 2);
            List<int> pointOwner = new List<int>(count * 2);
            List<ObjectId> unknownIds = new List<ObjectId>();

            for (int i = 0; i < count; i++)
            {
                PeditCandidate item = candidates[i];
                if (!item.HasEndpoints || item.Start == null || item.End == null)
                {
                    unknownIds.Add(item.Id);
                    continue;
                }
                BhPoint[] pts = new BhPoint[] { item.Start, item.End };
                for (int p = 0; p < 2; p++)
                {
                    BhPoint pt = pts[p];
                    int gx = (int)Math.Floor(pt.X / cell);
                    int gy = (int)Math.Floor(pt.Y / cell);
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            List<int> bucket;
                            if (!grid.TryGetValue(
                                PackCellKey(gx + dx, gy + dy),
                                out bucket))
                            {
                                continue;
                            }
                            for (int k = 0; k < bucket.Count; k++)
                            {
                                int entryIndex = bucket[k];
                                int other = pointOwner[entryIndex];
                                if (other == i)
                                {
                                    continue;
                                }
                                BhPoint opt = pointCoords[entryIndex];
                                double ox = pt.X - opt.X;
                                double oy = pt.Y - opt.Y;
                                if (ox * ox + oy * oy <= tolSq)
                                {
                                    UnionSets(parent, i, other);
                                }
                            }
                        }
                    }
                    int newIndex = pointCoords.Count;
                    pointCoords.Add(pt);
                    pointOwner.Add(i);
                    long key = PackCellKey(gx, gy);
                    List<int> selfBucket;
                    if (!grid.TryGetValue(key, out selfBucket))
                    {
                        selfBucket = new List<int>();
                        grid[key] = selfBucket;
                    }
                    selfBucket.Add(newIndex);
                }
            }

            Dictionary<int, List<ObjectId>> groups =
                new Dictionary<int, List<ObjectId>>();
            for (int i = 0; i < count; i++)
            {
                PeditCandidate item = candidates[i];
                if (!item.HasEndpoints || item.Start == null || item.End == null)
                {
                    continue;
                }
                int root = FindRoot(parent, i);
                List<ObjectId> group;
                if (!groups.TryGetValue(root, out group))
                {
                    group = new List<ObjectId>();
                    groups[root] = group;
                }
                group.Add(item.Id);
            }

            List<int> sortedRoots = new List<int>(groups.Keys);
            sortedRoots.Sort();

            List<ObjectId[]> batches = new List<ObjectId[]>();
            List<ObjectId> currentBin = new List<ObjectId>();
            for (int r = 0; r < sortedRoots.Count; r++)
            {
                List<ObjectId> comp = groups[sortedRoots[r]];
                if (comp.Count <= 1)
                {
                    continue;
                }
                if (comp.Count >= PeditBinTarget)
                {
                    batches.Add(comp.ToArray());
                    continue;
                }
                if (currentBin.Count > 0 &&
                    currentBin.Count + comp.Count > PeditBinTarget)
                {
                    batches.Add(currentBin.ToArray());
                    currentBin.Clear();
                }
                currentBin.AddRange(comp);
            }
            if (unknownIds.Count > 1)
            {
                batches.Add(unknownIds.ToArray());
            }
            if (currentBin.Count > 1)
            {
                batches.Add(currentBin.ToArray());
            }
            return batches;
        }
    }
}
