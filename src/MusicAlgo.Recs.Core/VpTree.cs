using System;
using System.Collections.Generic;
using System.Linq;

namespace MusicAlgo.Recs.Core;

public sealed class VpTreeAnnIndex : IAnnIndex
{
    private readonly IEmbeddingStore _embeddingStore;
    private Node? _root;
    private readonly object _buildLock = new();
    private bool _isBuilt;

    public VpTreeAnnIndex(IEmbeddingStore embeddingStore)
    {
        _embeddingStore = embeddingStore;
    }

    private sealed class Node
    {
        public string VantagePointId { get; set; } = string.Empty;
        public float[] VantagePointEmbedding { get; set; } = Array.Empty<float>();
        public double Threshold { get; set; }
        public Node? Left { get; set; }
        public Node? Right { get; set; }
    }

    private void EnsureBuilt()
    {
        if (_isBuilt) return;
        lock (_buildLock)
        {
            if (_isBuilt) return;
            BuildTree();
            _isBuilt = true;
        }
    }

    private void BuildTree()
    {
        var trackIds = _embeddingStore.GetAllTrackIds().ToList();
        var items = new List<(string Id, float[] Embedding)>();
        foreach (var id in trackIds)
        {
            if (_embeddingStore.TryGetTrackEmbedding(id, out var emb))
            {
                items.Add((id, emb));
            }
        }

        _root = BuildSubtree(items);
    }

    private Node? BuildSubtree(List<(string Id, float[] Embedding)> items)
    {
        if (items.Count == 0) return null;

        var node = new Node();
        var vp = items[0];
        node.VantagePointId = vp.Id;
        node.VantagePointEmbedding = vp.Embedding;

        if (items.Count == 1) return node;

        var distances = new List<(string Id, float[] Embedding, double Distance)>(items.Count - 1);
        for (var i = 1; i < items.Count; i++)
        {
            var item = items[i];
            var dist = CosineDistance(vp.Embedding, item.Embedding);
            distances.Add((item.Id, item.Embedding, dist));
        }

        distances.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        var medianIndex = distances.Count / 2;
        node.Threshold = distances[medianIndex].Distance;

        var leftItems = new List<(string Id, float[] Embedding)>(medianIndex);
        var rightItems = new List<(string Id, float[] Embedding)>(distances.Count - medianIndex);

        for (var i = 0; i < distances.Count; i++)
        {
            var item = distances[i];
            if (item.Distance < node.Threshold)
            {
                leftItems.Add((item.Id, item.Embedding));
            }
            else
            {
                rightItems.Add((item.Id, item.Embedding));
            }
        }

        node.Left = BuildSubtree(leftItems);
        node.Right = BuildSubtree(rightItems);

        return node;
    }

    public IReadOnlyList<(string TrackId, double Score)> Search(
        float[] vector,
        int k,
        HashSet<string>? excludeTrackIds = null)
    {
        EnsureBuilt();

        if (_root == null || k <= 0)
        {
            return Array.Empty<(string TrackId, double Score)>();
        }

        var nearestNeighbors = new List<(string TrackId, double Distance)>(k + 1);

        SearchRecursive(_root, vector, k, excludeTrackIds, nearestNeighbors);

        return nearestNeighbors
            .Select(nn => (nn.TrackId, Score: 1d - nn.Distance))
            .OrderByDescending(res => res.Score)
            .ToList();
    }

    private void SearchRecursive(
        Node node,
        float[] query,
        int k,
        HashSet<string>? excludeTrackIds,
        List<(string TrackId, double Distance)> nearest)
    {
        var dist = CosineDistance(node.VantagePointEmbedding, query);

        if (excludeTrackIds == null || !excludeTrackIds.Contains(node.VantagePointId))
        {
            InsertNeighbor(node.VantagePointId, dist, k, nearest);
        }

        var maxDistanceSoFar = nearest.Count < k ? double.MaxValue : nearest[^1].Distance;

        if (dist < node.Threshold)
        {
            if (node.Left != null && dist - maxDistanceSoFar < node.Threshold)
            {
                SearchRecursive(node.Left, query, k, excludeTrackIds, nearest);
            }
            maxDistanceSoFar = nearest.Count < k ? double.MaxValue : nearest[^1].Distance;
            if (node.Right != null && dist + maxDistanceSoFar >= node.Threshold)
            {
                SearchRecursive(node.Right, query, k, excludeTrackIds, nearest);
            }
        }
        else
        {
            if (node.Right != null && dist + maxDistanceSoFar >= node.Threshold)
            {
                SearchRecursive(node.Right, query, k, excludeTrackIds, nearest);
            }
            maxDistanceSoFar = nearest.Count < k ? double.MaxValue : nearest[^1].Distance;
            if (node.Left != null && dist - maxDistanceSoFar < node.Threshold)
            {
                SearchRecursive(node.Left, query, k, excludeTrackIds, nearest);
            }
        }
    }

    private static void InsertNeighbor(
        string trackId,
        double distance,
        int k,
        List<(string TrackId, double Distance)> nearest)
    {
        var idx = nearest.BinarySearch((trackId, distance), NeighborComparer.Instance);
        if (idx < 0) idx = ~idx;

        if (idx < k)
        {
            nearest.Insert(idx, (trackId, distance));
            if (nearest.Count > k)
            {
                nearest.RemoveAt(nearest.Count - 1);
            }
        }
    }

    private sealed class NeighborComparer : IComparer<(string TrackId, double Distance)>
    {
        public static readonly NeighborComparer Instance = new();
        public int Compare((string TrackId, double Distance) x, (string TrackId, double Distance) y) =>
            x.Distance.CompareTo(y.Distance);
    }

    private static double CosineDistance(float[] x, float[] y)
    {
        var similarity = Similarity.CosineSimilarity(x, y);
        return 1d - Math.Clamp(similarity, -1d, 1d);
    }
}
