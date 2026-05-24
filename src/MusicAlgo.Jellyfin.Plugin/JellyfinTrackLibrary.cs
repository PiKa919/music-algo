using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using Microsoft.Extensions.Logging;
using MusicAlgo.Recs.Core;

namespace MusicAlgo.Jellyfin.Plugin;

public sealed class JellyfinTrackLibrary : ITrackLibrary, IDisposable
{
    private readonly ILogger<JellyfinTrackLibrary> _logger;
    private readonly IItemRepository _itemRepository;
    private readonly ILibraryManager _libraryManager;
    private readonly object _lock = new();

    private Dictionary<string, TrackMetadata> _tracks = new(StringComparer.Ordinal);
    private bool _isLoaded;

    public JellyfinTrackLibrary(
        ILogger<JellyfinTrackLibrary> logger,
        IItemRepository itemRepository,
        ILibraryManager libraryManager)
    {
        _logger = logger;
        _itemRepository = itemRepository;
        _libraryManager = libraryManager;

        _libraryManager.ItemAdded += OnItemAdded;
        _libraryManager.ItemUpdated += OnItemUpdated;
        _libraryManager.ItemRemoved += OnItemRemoved;

        ReloadCache();
    }

    public IReadOnlyList<TrackMetadata> GetAllTracks()
    {
        EnsureLoaded();
        lock (_lock)
        {
            return _tracks.Values.ToList();
        }
    }

    public bool TryGetTrack(string trackId, out TrackMetadata track)
    {
        EnsureLoaded();
        lock (_lock)
        {
            return _tracks.TryGetValue(trackId, out track!);
        }
    }

    public void Dispose()
    {
        _libraryManager.ItemAdded -= OnItemAdded;
        _libraryManager.ItemUpdated -= OnItemUpdated;
        _libraryManager.ItemRemoved -= OnItemRemoved;
    }

    private void EnsureLoaded()
    {
        if (_isLoaded)
        {
            return;
        }

        lock (_lock)
        {
            if (_isLoaded)
            {
                return;
            }

            ReloadCache();
        }
    }

    private void ReloadCache()
    {
        var query = new InternalItemsQuery
        {
            Recursive = true,
            IsFolder = false,
            MediaTypes = new[] { MediaType.Audio },
            IncludeItemTypes = new[] { BaseItemKind.Audio }
        };

        var items = _itemRepository.GetItemList(query);
        var mapped = new Dictionary<string, TrackMetadata>(StringComparer.Ordinal);

        foreach (var item in items)
        {
            if (item is not Audio audio)
            {
                continue;
            }

            var track = MapAudio(audio);
            mapped[track.TrackId] = track;
        }

        lock (_lock)
        {
            _tracks = mapped;
            _isLoaded = true;
        }

        _logger.LogInformation("Loaded {Count} audio tracks from Jellyfin library.", mapped.Count);
    }

    private void OnItemAdded(object? sender, ItemChangeEventArgs e)
    {
        UpsertItem(e.Item);
    }

    private void OnItemUpdated(object? sender, ItemChangeEventArgs e)
    {
        UpsertItem(e.Item);
    }

    private void OnItemRemoved(object? sender, ItemChangeEventArgs e)
    {
        if (e.Item is null)
        {
            return;
        }

        lock (_lock)
        {
            _tracks.Remove(e.Item.Id.ToString());
        }
    }

    private void UpsertItem(BaseItem? item)
    {
        if (item is not Audio audio || audio.MediaType != MediaType.Audio)
        {
            return;
        }

        var track = MapAudio(audio);
        lock (_lock)
        {
            _tracks[track.TrackId] = track;
        }
    }

    private static TrackMetadata MapAudio(Audio audio)
    {
        var title = string.IsNullOrWhiteSpace(audio.Name)
            ? audio.FileNameWithoutExtension ?? string.Empty
            : audio.Name;

        var artist = ResolveArtists(audio.Artists, audio.AlbumArtists);
        var album = audio.Album ?? audio.AlbumEntity?.Name ?? string.Empty;
        var albumId = audio.AlbumEntity?.Id.ToString() ?? string.Empty;
        var durationSeconds = ToSeconds(audio.RunTimeTicks);
        var releaseDateUtc = ResolveReleaseDate(audio.PremiereDate, audio.ProductionYear);
        var genres = audio.Genres ?? Array.Empty<string>();

        return new TrackMetadata(
            audio.Id.ToString(),
            title,
            artist,
            album,
            albumId,
            durationSeconds,
            releaseDateUtc,
            genres);
    }

    private static string ResolveArtists(
        IReadOnlyList<string>? artists,
        IReadOnlyList<string>? albumArtists)
    {
        var list = (artists ?? Array.Empty<string>())
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToList();

        if (list.Count == 0)
        {
            list = (albumArtists ?? Array.Empty<string>())
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToList();
        }

        return list.Count == 0 ? "Unknown" : string.Join(", ", list);
    }

    private static int ToSeconds(long? ticks)
        => ticks.HasValue ? (int)Math.Max(0, TimeSpan.FromTicks(ticks.Value).TotalSeconds) : 0;

    private static DateTimeOffset? ResolveReleaseDate(DateTime? premiereDate, int? productionYear)
    {
        if (premiereDate.HasValue)
        {
            var utc = DateTime.SpecifyKind(premiereDate.Value, DateTimeKind.Utc);
            return new DateTimeOffset(utc);
        }

        if (productionYear.HasValue && productionYear.Value > 0)
        {
            return new DateTimeOffset(new DateTime(productionYear.Value, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        }

        return null;
    }
}
