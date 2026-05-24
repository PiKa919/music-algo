Jellyfin adapter layer (no Jellyfin dependencies).

Purpose:
- Bridge the core recommendation engine to Jellyfin concepts such as home sections and playlists.
- Keep the actual Jellyfin plugin implementation thin and focused on Jellyfin APIs.

This adapter exposes:
- JellyfinRecommendationFacade for recommendations and Billboard playlist planning.
- JellyfinPlaylistSpec for downstream playlist creation.

To integrate with Jellyfin, wire these outputs into a real plugin that uses Jellyfin's
library and playlist APIs.
