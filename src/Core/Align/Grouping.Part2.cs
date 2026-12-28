using System;
using System.Collections.Generic;

namespace PureCS.Core.Align
{
    public static partial class Grouping
    {
        internal sealed class MatchingEdge
        {
            public int Left;
            public int Right;
            public double Cost;

            public MatchingEdge(int left, int right, double cost)
            {
                Left = left;
                Right = right;
                Cost = cost;
            }
        }

        internal sealed class MatchedEdge
        {
            public int Left;
            public int Right;
            public double Cost;

            public MatchedEdge(int left, int right, double cost)
            {
                Left = left;
                Right = right;
                Cost = cost;
            }
        }

        private sealed class MatchingEdgeKey : IEquatable<MatchingEdgeKey>
        {
            public readonly int Left;
            public readonly int Right;

            public MatchingEdgeKey(int left, int right)
            {
                Left = left;
                Right = right;
            }

            public bool Equals(MatchingEdgeKey other)
            {
                return other != null &&
                    Left == other.Left && Right == other.Right;
            }

            public override bool Equals(object obj)
            {
                return Equals(obj as MatchingEdgeKey);
            }

            public override int GetHashCode()
            {
                return Left * 397 ^ Right;
            }
        }

        private sealed class MatchingAdjEdge
        {
            public int Right;
            public double Cost;

            public MatchingAdjEdge(int right, double cost)
            {
                Right = right;
                Cost = cost;
            }
        }

        private sealed class MatchingSideNode
        {
            public bool IsLeft;
            public int Node;

            public MatchingSideNode(bool isLeft, int node)
            {
                IsLeft = isLeft;
                Node = node;
            }
        }

        private sealed class FlowEdge
        {
            public int To;
            public int Capacity;
            public double Cost;
            public int Reverse;

            public FlowEdge(int to, int capacity, double cost, int reverse)
            {
                To = to;
                Capacity = capacity;
                Cost = cost;
                Reverse = reverse;
            }
        }

        private sealed class HeapItem
        {
            public double Distance;
            public int Node;

            public HeapItem(double distance, int node)
            {
                Distance = distance;
                Node = node;
            }
        }

        private sealed class MinHeap
        {
            private readonly List<HeapItem> _items = new List<HeapItem>();

            public int Count
            {
                get { return _items.Count; }
            }

            public void Push(HeapItem item)
            {
                _items.Add(item);
                int index = _items.Count - 1;
                while (index > 0)
                {
                    int parent = (index - 1) / 2;
                    if (!Less(_items[index], _items[parent]))
                    {
                        break;
                    }
                    HeapItem temporary = _items[index];
                    _items[index] = _items[parent];
                    _items[parent] = temporary;
                    index = parent;
                }
            }

            public HeapItem Pop()
            {
                HeapItem result = _items[0];
                int lastIndex = _items.Count - 1;
                _items[0] = _items[lastIndex];
                _items.RemoveAt(lastIndex);
                int index = 0;
                while (true)
                {
                    int left = index * 2 + 1;
                    if (left >= _items.Count)
                    {
                        break;
                    }
                    int right = left + 1;
                    int child = left;
                    if (right < _items.Count &&
                        Less(_items[right], _items[left]))
                    {
                        child = right;
                    }
                    if (!Less(_items[child], _items[index]))
                    {
                        break;
                    }
                    HeapItem temporary = _items[index];
                    _items[index] = _items[child];
                    _items[child] = temporary;
                    index = child;
                }
                return result;
            }

            private static bool Less(HeapItem first, HeapItem second)
            {
                if (first.Distance < second.Distance)
                {
                    return true;
                }
                if (first.Distance > second.Distance)
                {
                    return false;
                }
                return first.Node < second.Node;
            }
        }

        // V2 Source: src/core/align/grouping.py:104-246 (_solve_sparse_min_cost_matching)
        private static List<MatchedEdge> SolveSparseMinCostMatching(
            IList<MatchingEdge> edges,
            int nLeft,
            int nRight,
            double? maxAugmentCost)
        {
            List<MatchedEdge> empty = new List<MatchedEdge>();
            if (edges == null || edges.Count == 0 ||
                nLeft <= 0 || nRight <= 0)
            {
                return empty;
            }

            Dictionary<MatchingEdgeKey, double> bestEdge =
                new Dictionary<MatchingEdgeKey, double>();
            List<MatchingEdgeKey> bestOrder =
                new List<MatchingEdgeKey>();
            for (int index = 0; index < edges.Count; index++)
            {
                MatchingEdge edge = edges[index];
                MatchingEdgeKey key =
                    new MatchingEdgeKey(edge.Left, edge.Right);
                double existing;
                if (!bestEdge.TryGetValue(key, out existing))
                {
                    bestEdge[key] = edge.Cost;
                    bestOrder.Add(key);
                }
                else if (edge.Cost < existing)
                {
                    bestEdge[key] = edge.Cost;
                }
            }

            Dictionary<int, List<MatchingAdjEdge>> adjLeft =
                new Dictionary<int, List<MatchingAdjEdge>>();
            Dictionary<int, List<int>> adjRight =
                new Dictionary<int, List<int>>();
            for (int index = 0; index < bestOrder.Count; index++)
            {
                MatchingEdgeKey key = bestOrder[index];
                List<MatchingAdjEdge> leftEdges;
                if (!adjLeft.TryGetValue(key.Left, out leftEdges))
                {
                    leftEdges = new List<MatchingAdjEdge>();
                    adjLeft[key.Left] = leftEdges;
                }
                leftEdges.Add(new MatchingAdjEdge(
                    key.Right, bestEdge[key]));
                List<int> rightEdges;
                if (!adjRight.TryGetValue(key.Right, out rightEdges))
                {
                    rightEdges = new List<int>();
                    adjRight[key.Right] = rightEdges;
                }
                rightEdges.Add(key.Left);
            }

            Dictionary<int, bool> seenLeft = new Dictionary<int, bool>();
            Dictionary<int, bool> seenRight = new Dictionary<int, bool>();
            List<MatchedEdge> matchedOutput = new List<MatchedEdge>();
            List<int> leftStarts = new List<int>(adjLeft.Keys);
            leftStarts.Sort();

            for (int startIndex = 0;
                startIndex < leftStarts.Count;
                startIndex++)
            {
                int startLeft = leftStarts[startIndex];
                if (seenLeft.ContainsKey(startLeft))
                {
                    continue;
                }
                List<int> componentLeft = new List<int>();
                List<int> componentRight = new List<int>();
                List<MatchingSideNode> stack =
                    new List<MatchingSideNode>();
                stack.Add(new MatchingSideNode(true, startLeft));
                seenLeft[startLeft] = true;
                while (stack.Count > 0)
                {
                    MatchingSideNode current =
                        stack[stack.Count - 1];
                    stack.RemoveAt(stack.Count - 1);
                    if (current.IsLeft)
                    {
                        componentLeft.Add(current.Node);
                        List<MatchingAdjEdge> leftEdges;
                        if (adjLeft.TryGetValue(
                            current.Node, out leftEdges))
                        {
                            for (int edgeIndex = 0;
                                edgeIndex < leftEdges.Count;
                                edgeIndex++)
                            {
                                int rightNode =
                                    leftEdges[edgeIndex].Right;
                                if (!seenRight.ContainsKey(rightNode))
                                {
                                    seenRight[rightNode] = true;
                                    stack.Add(new MatchingSideNode(
                                        false, rightNode));
                                }
                            }
                        }
                    }
                    else
                    {
                        componentRight.Add(current.Node);
                        List<int> rightEdges;
                        if (adjRight.TryGetValue(
                            current.Node, out rightEdges))
                        {
                            for (int edgeIndex = 0;
                                edgeIndex < rightEdges.Count;
                                edgeIndex++)
                            {
                                int leftNode = rightEdges[edgeIndex];
                                if (!seenLeft.ContainsKey(leftNode))
                                {
                                    seenLeft[leftNode] = true;
                                    stack.Add(new MatchingSideNode(
                                        true, leftNode));
                                }
                            }
                        }
                    }
                }
                componentLeft.Sort();
                componentRight.Sort();
                int nl = componentLeft.Count;
                int nr = componentRight.Count;
                if (nl == 1 && nr == 1)
                {
                    int l0 = componentLeft[0];
                    int r0 = componentRight[0];
                    matchedOutput.Add(new MatchedEdge(
                        l0, r0, bestEdge[
                            new MatchingEdgeKey(l0, r0)]));
                    continue;
                }

                Dictionary<int, int> leftMap =
                    new Dictionary<int, int>();
                Dictionary<int, int> rightMap =
                    new Dictionary<int, int>();
                for (int index = 0; index < nl; index++)
                {
                    leftMap[componentLeft[index]] = index + 1;
                }
                for (int index = 0; index < nr; index++)
                {
                    rightMap[componentRight[index]] =
                        nl + 1 + index;
                }
                int source = 0;
                int sink = nl + nr + 1;
                int nodeCount = sink + 1;
                List<FlowEdge>[] graph = new List<FlowEdge>[nodeCount];
                for (int index = 0; index < nodeCount; index++)
                {
                    graph[index] = new List<FlowEdge>();
                }

                for (int index = 0; index < nl; index++)
                {
                    AddFlowEdge(
                        graph, source, 1 + index, 1, 0.0);
                }
                for (int index = 0; index < nr; index++)
                {
                    AddFlowEdge(
                        graph, nl + 1 + index, sink, 1, 0.0);
                }
                for (int leftIndex = 0;
                    leftIndex < componentLeft.Count;
                    leftIndex++)
                {
                    int leftOriginal = componentLeft[leftIndex];
                    int leftNode = leftMap[leftOriginal];
                    List<MatchingAdjEdge> leftEdges =
                        adjLeft[leftOriginal];
                    for (int edgeIndex = 0;
                        edgeIndex < leftEdges.Count;
                        edgeIndex++)
                    {
                        MatchingAdjEdge edge = leftEdges[edgeIndex];
                        AddFlowEdge(
                            graph,
                            leftNode,
                            rightMap[edge.Right],
                            1,
                            edge.Cost);
                    }
                }

                const double INF = 1.0e30;
                double[] potential = new double[nodeCount];
                double minimumCost = double.PositiveInfinity;
                for (int leftIndex = 0;
                    leftIndex < componentLeft.Count;
                    leftIndex++)
                {
                    int leftOriginal = componentLeft[leftIndex];
                    List<MatchingAdjEdge> leftEdges =
                        adjLeft[leftOriginal];
                    for (int edgeIndex = 0;
                        edgeIndex < leftEdges.Count;
                        edgeIndex++)
                    {
                        MatchingAdjEdge edge = leftEdges[edgeIndex];
                        double edgeCost = bestEdge[
                            new MatchingEdgeKey(
                                leftOriginal, edge.Right)];
                        if (edgeCost < minimumCost)
                        {
                            minimumCost = edgeCost;
                        }
                    }
                }
                if (minimumCost < 0.0)
                {
                    for (int index = 0; index < nr; index++)
                    {
                        potential[nl + 1 + index] = minimumCost;
                    }
                    potential[sink] = minimumCost;
                }

                int maxFlow = Math.Min(nl, nr);
                for (int flowIndex = 0;
                    flowIndex < maxFlow;
                    flowIndex++)
                {
                    double[] distance = new double[nodeCount];
                    int[] previousNode = new int[nodeCount];
                    int[] previousEdge = new int[nodeCount];
                    for (int index = 0; index < nodeCount; index++)
                    {
                        distance[index] = INF;
                        previousNode[index] = -1;
                        previousEdge[index] = -1;
                    }
                    distance[source] = 0.0;
                    MinHeap heap = new MinHeap();
                    heap.Push(new HeapItem(0.0, source));
                    while (heap.Count > 0)
                    {
                        HeapItem item = heap.Pop();
                        double currentDistance = item.Distance;
                        int currentNode = item.Node;
                        if (currentDistance >
                            distance[currentNode] + 1.0e-12)
                        {
                            continue;
                        }
                        double currentPotential =
                            potential[currentNode];
                        List<FlowEdge> nodeEdges =
                            graph[currentNode];
                        for (int edgeIndex = 0;
                            edgeIndex < nodeEdges.Count;
                            edgeIndex++)
                        {
                            FlowEdge edge = nodeEdges[edgeIndex];
                            if (edge.Capacity <= 0)
                            {
                                continue;
                            }
                            int nextNode = edge.To;
                            double nextDistance =
                                currentDistance +
                                edge.Cost +
                                currentPotential -
                                potential[nextNode];
                            if (nextDistance <
                                distance[nextNode] - 1.0e-12)
                            {
                                distance[nextNode] = nextDistance;
                                previousNode[nextNode] = currentNode;
                                previousEdge[nextNode] = edgeIndex;
                                heap.Push(new HeapItem(
                                    nextDistance, nextNode));
                            }
                        }
                    }
                    if (distance[sink] >= INF * 0.5)
                    {
                        break;
                    }
                    double trueCost =
                        distance[sink] + potential[sink] -
                        potential[source];
                    if (maxAugmentCost.HasValue &&
                        trueCost > maxAugmentCost.Value)
                    {
                        break;
                    }
                    for (int index = 0; index < nodeCount; index++)
                    {
                        if (distance[index] < INF * 0.5)
                        {
                            potential[index] += distance[index];
                        }
                    }
                    int node = sink;
                    while (node != source)
                    {
                        int previous = previousNode[node];
                        int edgeIndex = previousEdge[node];
                        FlowEdge edge = graph[previous][edgeIndex];
                        edge.Capacity -= 1;
                        graph[node][edge.Reverse].Capacity += 1;
                        node = previous;
                    }
                }

                for (int leftIndex = 0;
                    leftIndex < componentLeft.Count;
                    leftIndex++)
                {
                    int leftOriginal = componentLeft[leftIndex];
                    int leftNode = 1 + leftIndex;
                    List<FlowEdge> leftEdges = graph[leftNode];
                    for (int edgeIndex = 0;
                        edgeIndex < leftEdges.Count;
                        edgeIndex++)
                    {
                        FlowEdge edge = leftEdges[edgeIndex];
                        int target = edge.To;
                        if (nl + 1 <= target &&
                            target <= nl + nr &&
                            edge.Capacity == 0)
                        {
                            int rightOriginal =
                                componentRight[target - nl - 1];
                            matchedOutput.Add(new MatchedEdge(
                                leftOriginal,
                                rightOriginal,
                                bestEdge[new MatchingEdgeKey(
                                    leftOriginal, rightOriginal)]));
                            break;
                        }
                    }
                }
            }
            return matchedOutput;
        }

        private static void AddFlowEdge(
            List<FlowEdge>[] graph,
            int from,
            int to,
            int capacity,
            double cost)
        {
            int reverseForward = graph[to].Count;
            int reverseBackward = graph[from].Count;
            graph[from].Add(new FlowEdge(
                to, capacity, cost, reverseForward));
            graph[to].Add(new FlowEdge(
                from, 0, -cost, reverseBackward));
        }
    }
}
