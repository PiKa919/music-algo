using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MusicAlgo.Recs.Core;

namespace MusicAlgo.Jellyfin.Plugin;

public sealed class JellyfinPlayEventStore : IPlayEventStore
{
    private readonly ILogger<JellyfinPlayEventStore> _logger;
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    public JellyfinPlayEventStore(ILogger<JellyfinPlayEventStore> logger)
    {
        _logger = logger;
    }

    public IReadOnlyList<PlayEvent> GetRecentEvents(string userId, TimeSpan window)
    {
        var events = new List<PlayEvent>();
        var path = ResolveEventPath();

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return events;
        }

        var cutoff = DateTimeOffset.UtcNow - window;

        try
        {
            // Open stream with FileShare.ReadWrite so we never block or get locked out by other writes
            using var fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var streamReader = new StreamReader(fileStream, Encoding.UTF8);

            string? line;
            while ((line = streamReader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                try
                {
                    var playEvent = JsonSerializer.Deserialize<PlayEvent>(line, _jsonOptions);
                    if (playEvent != null &&
                        string.Equals(playEvent.UserId, userId, StringComparison.OrdinalIgnoreCase) &&
                        playEvent.TimestampUtc >= cutoff)
                    {
                        events.Add(playEvent);
                    }
                }
                catch (JsonException)
                {
                    // Ignore malformed lines gracefully
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reading play events from {Path}", path);
        }

        return events;
    }

    private static string? ResolveEventPath()
    {
        var basePath = MusicAlgoPlugin.Instance?.DataFolderPath;
        if (basePath == null)
        {
            return null;
        }
        return Path.Combine(basePath, "play_events.jsonl");
    }
}
