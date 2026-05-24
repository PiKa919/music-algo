using System;
using System.Collections.Generic;

namespace MusicAlgo.Recs.Core;

public interface IEmbeddingStore
{
    bool TryGetTrackEmbedding(string trackId, out float[] embedding);
    IEnumerable<string> GetAllTrackIds();
}

public interface IAnnIndex
{
    IReadOnlyList<(string TrackId, double Score)> Search(
        float[] vector,
        int k,
        HashSet<string>? excludeTrackIds = null);
}

public interface IPlayEventStore
{
    IReadOnlyList<PlayEvent> GetRecentEvents(string userId, TimeSpan window);
}

public interface ITrackLibrary
{
    IReadOnlyList<TrackMetadata> GetAllTracks();
    bool TryGetTrack(string trackId, out TrackMetadata track);
}

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
