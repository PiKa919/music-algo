using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MusicAlgo.Recs.Core;

namespace MusicAlgo.Jellyfin.Plugin;

public sealed class PlaybackEventService : IHostedService, IDisposable
{
    private readonly ILogger<PlaybackEventService> _logger;
    private readonly ISessionManager _sessionManager;
    private readonly IServiceProvider _serviceProvider;
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);
    private readonly object _writeLock = new();
    private string? _eventPath;

    public PlaybackEventService(
        ILogger<PlaybackEventService> logger,
        ISessionManager sessionManager,
        IServiceProvider serviceProvider)
    {
        _logger = logger;
        _sessionManager = sessionManager;
        _serviceProvider = serviceProvider;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _eventPath = ResolveEventPath();

        _sessionManager.PlaybackStart += OnPlaybackStart;
        _sessionManager.PlaybackProgress += OnPlaybackProgress;
        _sessionManager.PlaybackStopped += OnPlaybackStopped;

        _logger.LogInformation(
            "Playback event capture enabled. Writing to {EventPath}",
            _eventPath ?? "<unknown>");

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _sessionManager.PlaybackStart -= OnPlaybackStart;
        _sessionManager.PlaybackProgress -= OnPlaybackProgress;
        _sessionManager.PlaybackStopped -= OnPlaybackStopped;

        return Task.CompletedTask;
    }

    public void Dispose()
    {
        // No unmanaged resources.
    }

    private void OnPlaybackStart(object? sender, PlaybackProgressEventArgs e)
    {
        if (!IsAudio(e))
        {
            return;
        }

        _logger.LogInformation(
            "Playback start: User={UserId} Track={TrackId} Session={SessionId}",
            GetUserId(e.Session),
            GetTrackId(e.MediaInfo?.Id, e.Item?.Id),
            e.Session?.Id ?? "unknown");
    }

    private void OnPlaybackProgress(object? sender, PlaybackProgressEventArgs e)
    {
        if (!IsAudio(e) || e.IsPaused)
        {
            return;
        }

        _logger.LogDebug(
            "Playback progress: User={UserId} Track={TrackId} PositionTicks={Ticks}",
            GetUserId(e.Session),
            GetTrackId(e.MediaInfo?.Id, e.Item?.Id),
            e.PlaybackPositionTicks ?? 0);
    }

    private void OnPlaybackStopped(object? sender, PlaybackStopEventArgs e)
    {
        if (!IsAudio(e))
        {
            return;
        }

        var playEvent = BuildPlayEvent(e);
        if (playEvent is null)
        {
            return;
        }

        AppendEvent(playEvent);

        _logger.LogInformation(
            "Playback stop: User={UserId} Track={TrackId} Completed={Completed}",
            playEvent.UserId,
            playEvent.TrackId,
            playEvent.Completed);

        // Dynamic dynamic playlist updates upon play completions or skips
        if (playEvent.Completed || playEvent.Skipped || playEvent.PlayedSeconds > 10)
        {
            var playlistService = _serviceProvider.GetService(typeof(RecommendationPlaylistService))
                as RecommendationPlaylistService;
            playlistService?.RefreshPlaylists(playEvent.UserId);
        }
    }

    private static bool IsAudio(PlaybackProgressEventArgs e)
        => e.MediaInfo?.MediaType == MediaType.Audio || e.Item?.MediaType == MediaType.Audio;

    private static bool IsAudio(PlaybackStopEventArgs e)
        => e.MediaInfo?.MediaType == MediaType.Audio || e.Item?.MediaType == MediaType.Audio;

    private PlayEvent? BuildPlayEvent(PlaybackStopEventArgs e)
    {
        if (e.Session is null)
        {
            return null;
        }

        var trackId = GetTrackId(e.MediaInfo?.Id, e.Item?.Id);
        if (trackId == "unknown")
        {
            return null;
        }

        var playedSeconds = ToSeconds(e.PlaybackPositionTicks ?? 0);
        var durationSeconds = ToSeconds(e.MediaInfo?.RunTimeTicks ?? e.Item?.RunTimeTicks ?? 0);
        var completed = e.PlayedToCompletion;
        var skipped = !completed && durationSeconds > 0 && playedSeconds < Math.Min(30, Math.Max(1, durationSeconds / 10));

        return new PlayEvent(
            e.Session.UserId.ToString(),
            trackId,
            DateTimeOffset.UtcNow,
            playedSeconds,
            durationSeconds,
            completed,
            skipped);
    }

    private void AppendEvent(PlayEvent playEvent)
    {
        if (string.IsNullOrWhiteSpace(_eventPath))
        {
            _logger.LogWarning("Playback event path is unavailable; skipping write.");
            return;
        }

        var json = JsonSerializer.Serialize(playEvent, _jsonOptions);
        var directory = Path.GetDirectoryName(_eventPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        lock (_writeLock)
        {
            File.AppendAllText(_eventPath, json + Environment.NewLine);
        }
    }

    private static int ToSeconds(long ticks)
        => ticks <= 0 ? 0 : (int)Math.Max(0, TimeSpan.FromTicks(ticks).TotalSeconds);

    private static string GetTrackId(Guid? mediaInfoId, Guid? itemId)
    {
        var resolved = mediaInfoId ?? itemId ?? Guid.Empty;
        return resolved == Guid.Empty ? "unknown" : resolved.ToString();
    }

    private static string GetUserId(SessionInfo? session)
        => session?.UserId.ToString() ?? "unknown";

    private static string? ResolveEventPath()
    {
        var basePath = MusicAlgoPlugin.Instance?.DataFolderPath;
        if (string.IsNullOrWhiteSpace(basePath))
        {
            return null;
        }

        return Path.Combine(basePath, "play_events.jsonl");
    }
}
