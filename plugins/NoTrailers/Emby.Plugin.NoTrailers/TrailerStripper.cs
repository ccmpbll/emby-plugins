using System;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Logging;

namespace Emby.Plugin.NoTrailers
{
    /// <summary>Clears RemoteTrailers whenever an item is added or updated (metadata refreshes re-add them from TMDb).</summary>
    public class TrailerStripper : IServerEntryPoint
    {
        private readonly ILibraryManager _libraryManager;
        private readonly ILogger _logger;

        public TrailerStripper(ILibraryManager libraryManager, ILogManager logManager)
        {
            _libraryManager = libraryManager;
            _logger = logManager.GetLogger("NoTrailers");
        }

        /// <summary>Clears an item's remote trailers. Returns false when there was nothing to clear.</summary>
        public static bool Strip(ILibraryManager libraryManager, BaseItem item)
        {
            // Guard: only write when there is something to remove, so our own update doesn't loop.
            if (item.RemoteTrailers == null || item.RemoteTrailers.Length == 0)
            {
                return false;
            }

            item.RemoteTrailers = Array.Empty<string>();
            libraryManager.UpdateItem(item, item.GetParent(), ItemUpdateType.MetadataEdit);
            return true;
        }

        public void Run()
        {
            _libraryManager.ItemAdded += OnItemChanged;
            _libraryManager.ItemUpdated += OnItemChanged;
        }

        public void Dispose()
        {
            _libraryManager.ItemAdded -= OnItemChanged;
            _libraryManager.ItemUpdated -= OnItemChanged;
        }

        private void OnItemChanged(object sender, ItemChangeEventArgs e)
        {
            var item = e.Item;
            if (item.RemoteTrailers == null || item.RemoteTrailers.Length == 0)
            {
                return;
            }

            // Off the event thread: the library manager raises these synchronously.
            Task.Run(() =>
            {
                try
                {
                    if (Strip(_libraryManager, item))
                    {
                        _logger.Info("Removed remote trailers from {0} ({1})", item.Name, item.InternalId);
                    }
                }
                catch (Exception ex)
                {
                    _logger.ErrorException("Failed to remove remote trailers from {0}", ex, item.Name);
                }
            });
        }
    }
}
