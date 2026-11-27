using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Tasks;

namespace Emby.Plugin.NoTrailers
{
    /// <summary>Sweeps the whole library and clears remote trailers. Runs at startup and daily.</summary>
    public class StripTrailersTask : IScheduledTask
    {
        private readonly ILibraryManager _libraryManager;
        private readonly ILogger _logger;

        public StripTrailersTask(ILibraryManager libraryManager, ILogManager logManager)
        {
            _libraryManager = libraryManager;
            _logger = logManager.GetLogger("NoTrailers");
        }

        public string Name => "Remove remote trailers";

        public string Key => "NoTrailersStripRemoteTrailers";

        public string Description => "Clears remote trailer links from all movies, series and episodes.";

        public string Category => "No Trailers";

        public Task Execute(CancellationToken cancellationToken, IProgress<double> progress)
        {
            var items = _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = new[] { "Movie", "Series", "Season", "Episode" },
                Recursive = true,
                IsVirtualItem = false,
            });

            var cleared = 0;
            for (var i = 0; i < items.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (TrailerStripper.Strip(_libraryManager, items[i]))
                {
                    cleared++;
                }

                progress.Report(100.0 * (i + 1) / items.Length);
            }

            _logger.Info("Removed remote trailers from {0} of {1} items", cleared, items.Length);
            return Task.CompletedTask;
        }

        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
        {
            return new[]
            {
                new TaskTriggerInfo { Type = TaskTriggerInfo.TriggerStartup },
                new TaskTriggerInfo { Type = TaskTriggerInfo.TriggerDaily, TimeOfDayTicks = TimeSpan.FromHours(4).Ticks },
            };
        }
    }
}
