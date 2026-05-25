using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Playlists;
using Microsoft.Extensions.Logging;
using MusicAlgo.Jellyfin.Adapter;
using Jellyfin.Data.Enums;

namespace MusicAlgo.Jellyfin.Plugin;

public sealed class JellyfinPlaylistWriter : IJellyfinPlaylistWriter
{
    private readonly ILogger<JellyfinPlaylistWriter> _logger;
    private readonly IPlaylistManager _playlistManager;
    private readonly ILibraryManager _libraryManager;

    public JellyfinPlaylistWriter(
        ILogger<JellyfinPlaylistWriter> logger,
        IPlaylistManager playlistManager,
        ILibraryManager libraryManager)
    {
        _logger = logger;
        _playlistManager = playlistManager;
        _libraryManager = libraryManager;
    }

    public void UpsertPlaylist(JellyfinPlaylistSpec spec)
    {
        try
        {
            var userGuid = Guid.Parse(spec.UserId);

            // Fetch playlists using standard BaseItemKind.Playlist
            var query = new InternalItemsQuery
            {
                IncludeItemTypes = new[] { BaseItemKind.Playlist },
                Recursive = true
            };

            var userPlaylists = _libraryManager.GetItemList(query);
            var playlist = userPlaylists
                .FirstOrDefault(p => string.Equals(p.Name, spec.Name, StringComparison.OrdinalIgnoreCase));

            var trackGuids = spec.TrackIds
                .Select(id => Guid.TryParse(id, out var g) ? g : Guid.Empty)
                .Where(g => g != Guid.Empty)
                .ToList();

            if (playlist == null)
            {
                _logger.LogInformation("Creating new smart playlist: {PlaylistName} for User {UserId}", spec.Name, spec.UserId);
                
                // Invoke CreatePlaylist dynamically via reflection
                var createMethod = _playlistManager.GetType()
                    .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(m => m.Name.Contains("CreatePlaylist"));

                if (createMethod != null)
                {
                    // Create Request using reflection or simple object initialization
                    var requestType = createMethod.GetParameters()[0].ParameterType;
                    var request = Activator.CreateInstance(requestType);

                    requestType.GetProperty("Name")?.SetValue(request, spec.Name);
                    requestType.GetProperty("UserId")?.SetValue(request, userGuid);
                    requestType.GetProperty("ItemIdList")?.SetValue(request, trackGuids.ToArray());

                    createMethod.Invoke(_playlistManager, new[] { request });
                }
                else
                {
                    _logger.LogError("Could not find CreatePlaylist method on IPlaylistManager.");
                }
            }
            else
            {
                _logger.LogInformation("Updating existing smart playlist: {PlaylistName} with {Count} tracks", spec.Name, trackGuids.Count);

                var playlistItem = playlist;

                // 1. Retrieve children
                var getChildrenMethod = playlistItem.GetType().GetMethod("GetChildren", BindingFlags.Public | BindingFlags.Instance)
                    ?? playlistItem.GetType().GetMethod("GetChildren");

                if (getChildrenMethod != null)
                {
                    var children = (IEnumerable<BaseItem>)getChildrenMethod.Invoke(playlistItem, new object?[] { null })!;
                    var currentItemIds = children.Select(c => c.Id).ToList();

                    // 2. Remove children via reflection
                    if (currentItemIds.Count > 0)
                    {
                        InvokePlaylistMethod("Remove", playlistItem.Id, currentItemIds, userGuid);
                    }
                }

                // 3. Add new tracks via reflection
                if (trackGuids.Count > 0)
                {
                    InvokePlaylistMethod("Add", playlistItem.Id, trackGuids, userGuid);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error upserting smart playlist: {PlaylistName}", spec.Name);
        }
    }

    private void InvokePlaylistMethod(string action, Guid playlistId, System.Collections.IList itemIds, Guid userId)
    {
        var methods = _playlistManager.GetType()
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.Name.Contains(action) && m.Name.Contains("Playlist"))
            .ToList();

        foreach (var method in methods)
        {
            var parameters = method.GetParameters();
            if (parameters.Length >= 3 && parameters[0].ParameterType == typeof(Guid))
            {
                try
                {
                    // Match argument types dynamically
                    var args = new object[parameters.Length];
                    args[0] = playlistId;
                    
                    // Convert list to parameter array type
                    var listType = parameters[1].ParameterType;
                    if (listType.IsArray)
                    {
                        var elementType = listType.GetElementType()!;
                        var array = Array.CreateInstance(elementType, itemIds.Count);
                        itemIds.CopyTo(array, 0);
                        args[1] = array;
                    }
                    else
                    {
                        args[1] = itemIds;
                    }

                    args[2] = userId;

                    method.Invoke(_playlistManager, args);
                    return;
                }
                catch
                {
                    // Try next overload
                }
            }
        }

        _logger.LogError("Could not find dynamic method to {Action} items for playlist {Id}", action, playlistId);
    }
}
