using System;
using System.Collections.Generic;
using Xunit;
using MusicAlgo.Recs.Core;

namespace MusicAlgo.Recs.Core.Tests;

public class UserEmbeddingUpdaterTests
{
    [Fact]
    public void Update_ClampsAlphaAboveOne_ToTrackEmbedding()
    {
        var updater = new UserEmbeddingUpdater();
        var current = new float[] { 0.2f, 0.8f };
        var track = new float[] { 1f, 0f };

        var next = updater.Update(current, track, 5.0d);

        Assert.Equal(1.0d, (double)next[0], 6);
        Assert.Equal(0.0d, (double)next[1], 6);
    }

    [Fact]
    public void BuildFromEvents_UsesCompletionWeightedUpdates()
    {
        var now = DateTimeOffset.UtcNow;
        var events = new[]
        {
            new PlayEvent("u1", "a", now.AddMinutes(-2), 100, 100, true, false),
            new PlayEvent("u1", "b", now.AddMinutes(-1), 50, 100, false, false)
        };

        var store = new InMemoryEmbeddingStore(new Dictionary<string, float[]>
        {
            ["a"] = new[] { 1f, 0f },
            ["b"] = new[] { 0f, 1f }
        });

        var updater = new UserEmbeddingUpdater();
        var embedding = updater.BuildFromEvents(events, store, 0.5d);

        Assert.Equal(2, embedding.Length);
        Assert.Equal(0.75d, (double)embedding[0], 3);
        Assert.Equal(0.25d, (double)embedding[1], 3);
    }
}
