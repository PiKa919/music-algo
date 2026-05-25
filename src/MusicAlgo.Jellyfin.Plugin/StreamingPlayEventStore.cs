using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MusicAlgo.Recs.Core;

namespace MusicAlgo.Jellyfin.Plugin;

public sealed class StreamingPlayEventStore : IPlayEventStore
{
    private readonly ILogger<StreamingPlayEventStore> _logger;
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);
    
    private readonly List<PlayEvent> _cache = new();
    private readonly object _syncLock = new();
    private long _lastReadOffset;
    private bool _isFullyInitialized;

    public StreamingPlayEventStore(ILogger<StreamingPlayEventStore> logger)
    {
        _logger = logger;
    }

    public IReadOnlyList<PlayEvent> GetRecentEvents(string userId, TimeSpan window)
    {
        EnsureSynced();

        var cutoff = DateTimeOffset.UtcNow - window;
        lock (_syncLock)
        {
            return _cache
                .Where(e => string.Equals(e.UserId, userId, StringComparison.OrdinalIgnoreCase) && e.TimestampUtc >= cutoff)
                .ToList();
        }
    }

    private void EnsureSynced()
    {
        var path = ResolveEventPath();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        lock (_syncLock)
        {
            try
            {
                var fileInfo = new FileInfo(path);
                if (!_isFullyInitialized)
                {
                    LoadAllEvents(path);
                    _lastReadOffset = fileInfo.Length;
                    _isFullyInitialized = true;
                    return;
                }

                if (fileInfo.Length < _lastReadOffset)
                {
                    _cache.Clear();
                    LoadAllEvents(path);
                    _lastReadOffset = fileInfo.Length;
                    return;
                }

                if (fileInfo.Length > _lastReadOffset)
                {
                    ReadIncremental(path);
                    _lastReadOffset = fileInfo.Length;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error syncing playback event stream from {Path}", path);
            }
        }
    }

    private void LoadAllEvents(string path)
    {
        using var fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var streamReader = new StreamReader(fileStream, Encoding.UTF8);

        string? line;
        while ((line = streamReader.ReadLine()) != null)
        {
            ParseAndCacheLine(line);
        }
    }

    private void ReadIncremental(string path)
    {
        using var fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        fileStream.Seek(_lastReadOffset, SeekOrigin.Begin);
        using var streamReader = new StreamReader(fileStream, Encoding.UTF8);

        string? line;
        while ((line = streamReader.ReadLine()) != null)
        {
            ParseAndCacheLine(line);
        }
    }

    private void ParseAndCacheLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        try
        {
            var playEvent = JsonSerializer.Deserialize<PlayEvent>(line, _jsonOptions);
            if (playEvent != null)
            {
                _cache.Add(playEvent);
            }
        }
        catch (JsonException)
        {
            // Ignore malformed logs gracefully
        }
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
