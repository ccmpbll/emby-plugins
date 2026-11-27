using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Drawing;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Playlists;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Tasks;

namespace Emby.Plugin.Shuffle
{
    /// <summary>
    /// For every user and every series tagged "shuffle" that the user can see, rebuilds the
    /// playlist "&lt;Series&gt; - Shuffled": unwatched episodes in random order first, then watched
    /// ones, least recently played first. Playlists for series that lost the tag are deleted.
    /// </summary>
    public class BuildShufflePlaylistsTask : IScheduledTask
    {
        private const string Tag = "shuffle";
        private const string Suffix = " - Shuffled";
        private const int MaxEpisodes = 100;

        private static readonly Random Rng = new Random();

        private readonly ILibraryManager _libraryManager;
        private readonly IUserManager _userManager;
        private readonly IUserDataManager _userDataManager;
        private readonly IPlaylistManager _playlistManager;
        private readonly IImageProcessor _imageProcessor;
        private readonly IApplicationPaths _appPaths;
        private readonly IProviderManager _providerManager;
        private readonly IFileSystem _fileSystem;
        private readonly ILogger _logger;

        public BuildShufflePlaylistsTask(
            ILibraryManager libraryManager,
            IUserManager userManager,
            IUserDataManager userDataManager,
            IPlaylistManager playlistManager,
            IImageProcessor imageProcessor,
            IApplicationPaths appPaths,
            IProviderManager providerManager,
            IFileSystem fileSystem,
            ILogManager logManager)
        {
            _libraryManager = libraryManager;
            _userManager = userManager;
            _userDataManager = userDataManager;
            _playlistManager = playlistManager;
            _imageProcessor = imageProcessor;
            _appPaths = appPaths;
            _providerManager = providerManager;
            _fileSystem = fileSystem;
            _logger = logManager.GetLogger("Shuffle");
        }

        public string Name => "Build shuffle playlists";

        public string Key => "ShuffleBuildPlaylists";

        public string Description => "Rebuilds \"<Series> - Shuffled\" playlists for series tagged \"shuffle\".";

        public string Category => "Shuffle Playlists";

        public async Task Execute(CancellationToken cancellationToken, IProgress<double> progress)
        {
            var users = _userManager.Users;
            var tagged = new Dictionary<long, Series>();

            for (var u = 0; u < users.Length; u++)
            {
                var user = users[u];
                var series = _libraryManager.GetItemList(new InternalItemsQuery
                {
                    User = user,
                    IncludeItemTypes = new[] { "Series" },
                    Recursive = true,
                }).OfType<Series>()
                  .Where(s => s.Tags.Any(t => string.Equals(t, Tag, StringComparison.OrdinalIgnoreCase)))
                  .ToList();

                var existing = _libraryManager.GetItemList(new InternalItemsQuery
                {
                    User = user,
                    IncludeItemTypes = new[] { "Playlist" },
                    Recursive = true,
                }).OfType<Playlist>()
                  .Where(p => p.Name.EndsWith(Suffix, StringComparison.Ordinal))
                  .ToList();

                foreach (var s in series)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    tagged[s.InternalId] = s;
                    try
                    {
                        await RebuildAsync(user, s, existing).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        _logger.ErrorException("Failed to build shuffle playlist for {0} / {1}", ex, user.Name, s.Name);
                    }
                }

                // Series that lost the tag: remove their shuffle playlists.
                var wanted = new HashSet<string>(series.Select(s => s.Name + Suffix), StringComparer.Ordinal);
                foreach (var p in existing.Where(p => !wanted.Contains(p.Name)))
                {
                    _logger.Info("Removing {0} for {1} (series no longer tagged)", p.Name, user.Name);
                    _libraryManager.DeleteItem(p, new DeleteOptions { DeleteFileLocation = true });
                }

                progress.Report(90.0 * (u + 1) / users.Length);
            }

            try
            {
                await UpdatePlaylistsTileAsync(tagged.Values.ToList(), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.ErrorException("Failed to update the Playlists tile", ex);
            }

            progress.Report(100);
        }

        private async Task RebuildAsync(User user, Series series, List<Playlist> existing)
        {
            var name = series.Name + Suffix;

            var episodes = _libraryManager.GetItemList(new InternalItemsQuery
            {
                User = user,
                IncludeItemTypes = new[] { "Episode" },
                AncestorIds = new[] { series.InternalId },
                Recursive = true,
                IsVirtualItem = false,
            }).OfType<Episode>()
              .Where(e => (e.ParentIndexNumber ?? 0) > 0) // skip specials
              .Select(e => new { Item = e, Data = _userDataManager.GetUserData(user, e), Key = Rng.Next() })
              .ToList();

            // Unwatched first (random), then watched: never-dated first, then oldest last-played.
            var ordered = episodes
                .OrderBy(e => e.Data != null && e.Data.Played)
                .ThenBy(e => e.Data?.LastPlayedDate ?? DateTimeOffset.MinValue)
                .ThenBy(e => e.Key)
                .Take(MaxEpisodes)
                .Select(e => e.Item.InternalId)
                .ToArray();

            foreach (var old in existing.Where(p => p.Name == name))
            {
                _libraryManager.DeleteItem(old, new DeleteOptions { DeleteFileLocation = true });
            }

            if (ordered.Length == 0)
            {
                return;
            }

            var result = await _playlistManager.CreatePlaylist(new PlaylistCreationRequest
            {
                Name = name,
                ItemIdList = ordered,
                MediaType = "Video",
                User = user,
            }).ConfigureAwait(false);

            // Cover = the series poster.
            var poster = series.GetImageInfo(ImageType.Primary, 0);
            if (poster != null && _libraryManager.GetItemById(result.Id) is Playlist playlist)
            {
                playlist.SetImage(new ItemImageInfo { Path = poster.Path, Type = ImageType.Primary, DateModified = poster.DateModified }, 0);
                _libraryManager.UpdateItem(playlist, playlist.GetParent(), ItemUpdateType.ImageUpdate);
            }

            _logger.Info("Built {0} for {1}: {2} episodes", name, user.Name, ordered.Length);
        }

        private async Task UpdatePlaylistsTileAsync(List<Series> series, CancellationToken cancellationToken)
        {
            if (series.Count == 0 || !_imageProcessor.SupportsImageCollageCreation)
            {
                return;
            }

            var folder = _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = new[] { "CollectionFolder" },
            }).OfType<CollectionFolder>()
              .FirstOrDefault(f => string.Equals(f.CollectionType, "playlists", StringComparison.OrdinalIgnoreCase));
            if (folder == null)
            {
                return;
            }

            var images = series
                .OrderBy(_ => Rng.Next())
                .Select(s => s.GetImageInfo(ImageType.Primary, 0))
                .Where(i => i != null)
                .Take(4)
                .ToArray();
            if (images.Length == 0)
            {
                return;
            }

            var dir = Path.Combine(_appPaths.DataPath, "shuffle-playlists");
            Directory.CreateDirectory(dir);
            var output = Path.Combine(dir, "playlists-tile-" + DateTime.UtcNow.Ticks + ".jpg");

            await _imageProcessor.CreateImageCollage(new ImageCollageOptions
            {
                Images = images,
                OutputPath = output,
                Width = 640,
                Height = 360,
            }, cancellationToken).ConfigureAwait(false);

            // Save the way an uploaded image is saved (copied into the library's own image
            // location, image cache updated), so the home screen's view list picks it up too.
            await _providerManager.SaveImage(
                folder,
                _libraryManager.GetLibraryOptions(folder),
                output,
                "image/jpeg".AsMemory(),
                ImageType.Primary,
                null,
                null,
                Array.Empty<long>(),
                new DirectoryService(_fileSystem),
                true,
                cancellationToken).ConfigureAwait(false);

            File.Delete(output);

            // SaveImage updates the item in memory only; persist it, or the database keeps
            // pointing at the previous (now deleted) image file.
            _libraryManager.UpdateItem(folder, folder.GetParent(), ItemUpdateType.ImageUpdate);

            _logger.Info("Updated Playlists tile from {0} posters", images.Length);
        }

        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
        {
            return new[]
            {
                new TaskTriggerInfo { Type = TaskTriggerInfo.TriggerStartup },
                new TaskTriggerInfo { Type = TaskTriggerInfo.TriggerDaily, TimeOfDayTicks = TimeSpan.FromHours(4.5).Ticks },
            };
        }
    }
}
