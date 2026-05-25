using System;
using System.Collections.Generic;
using System.Linq;
using MusicAlgo.Recs.Core;

namespace MusicAlgo.Recs.Core.Tests;

internal sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; }
}

internal sealed class InMemoryPlayEventStoreForTests : IPlayEventStore
{
    private readonly List<PlayEvent> _events;

    public InMemoryPlayEventStoreForTests(IEnumerable<PlayEvent> events)
    {
        _events = events.ToList();
    }

    public IReadOnlyList<PlayEvent> GetRecentEvents(string userId, TimeSpan window)
    {
        var cutoff = DateTimeOffset.UtcNow - window;
        return _events
            .Where(e => e.UserId == userId && e.TimestampUtc >= cutoff)
            .ToList();
    }
}

internal sealed class InMemoryTrackLibraryForTests : ITrackLibrary
{
    private readonly Dictionary<string, TrackMetadata> _tracks;

    public InMemoryTrackLibraryForTests(IEnumerable<TrackMetadata> tracks)
    {
        _tracks = tracks.ToDictionary(t => t.TrackId, t => t, StringComparer.Ordinal);
    }

    public IReadOnlyList<TrackMetadata> GetAllTracks() => _tracks.Values.ToList();

    public bool TryGetTrack(string trackId, out TrackMetadata track)
        => _tracks.TryGetValue(trackId, out track!);
}
