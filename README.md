# emby-plugins

Server plugins for Emby.

## No Trailers

Removes remote (YouTube) trailer links from movies, series, seasons and episodes, so clients never show a Trailer button. Emby has no setting for this, and its item API ignores edits to `RemoteTrailers`.

- Clears links when an item is added or updated, so a TMDb metadata refresh can't bring them back.
- Scheduled task **Remove remote trailers** (category No Trailers) sweeps the whole library at startup and daily at 04:00.
- Local trailer files are left alone.

Built against `MediaBrowser.Server.Core` 4.9.1.90, `netstandard2.0`. Used on Emby 4.10.2.

### Install

Copy `Emby.Plugin.NoTrailers.dll` from the latest release into Emby's `plugins` folder (inside the config folder), then restart Emby.

## Shuffle Playlists

Emby's Shuffle for a series keeps picking from the same few episodes. This plugin builds a real shuffle as a playlist instead.

- Tag a series `shuffle` (Edit metadata → Tags). For every user who can see it, the plugin builds the playlist **<Series> - Shuffled**: up to 100 episodes, unwatched first in random order, then watched ones, least recently played first. Specials (season 0) are skipped.
- Each playlist uses the series poster as its cover. The Playlists library tile is redrawn as a collage of up to 4 tagged series posters.
- Scheduled task **Build shuffle playlists** (category Shuffle Playlists) runs at startup and daily at 04:30. Remove the tag and the next run deletes that series' playlists.
- Any playlist whose name ends in ` - Shuffled` is treated as the plugin's own and may be replaced or deleted.

Play the playlist in order on the client; don't press Shuffle on it.
