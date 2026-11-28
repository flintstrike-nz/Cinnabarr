using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Download.Engine;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.History;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.Games.Search
{
    public class GameRelease
    {
        public string Guid { get; set; }
        public string Title { get; set; }
        public long Size { get; set; }
        public int? Seeders { get; set; }
        public int? Leechers { get; set; }
        public int IndexerId { get; set; }
        public string Indexer { get; set; }
        public DateTime PublishDate { get; set; }
        public string InfoUrl { get; set; }
    }

    public class GameSearchException : Exception
    {
        public GameSearchException(string message, Exception innerException = null)
            : base(message, innerException)
        {
        }
    }

    public interface IGameSearchService
    {
        // Searches the interactive-search indexers for torrents of a platform's games.
        Task<List<GameRelease>> Search(string query, string platformKey);

        // Sends a release from the last searches to the built-in engine, into the platform's folder of a Games root
        // folder. Returns the download id.
        Task<string> Grab(int indexerId, string guid, string platformKey, int rootFolderId);
    }

    /// <summary>
    /// Games search (docs/cinnabarr/GAMES.md section 2): a text search of the owner's indexers in the console categories,
    /// and a grab that downloads the release into the Games library. There is no wanted list or automatic search, and
    /// Cinnabarr doesn't judge releases: the owner picks one, and is responsible for having the right to it.
    /// </summary>
    public class GameSearchService : IGameSearchService, IHandle<TrackedDownloadRefreshedEvent>
    {
        private static readonly TimeSpan ReleaseLifetime = TimeSpan.FromMinutes(30);

        private readonly IIndexerFactory _indexerFactory;
        private readonly IIndexerQueryService _indexerQueryService;
        private readonly IRootFolderService _rootFolderService;
        private readonly IEngineControlService _engineControlService;
        private readonly IHttpClient _httpClient;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly ICached<TorrentInfo> _releases;
        private readonly Logger _logger;

        // Game downloads already seen finished, so each one queues one scan.
        private readonly HashSet<string> _finished = new(StringComparer.OrdinalIgnoreCase);

        public GameSearchService(IIndexerFactory indexerFactory,
                                 IIndexerQueryService indexerQueryService,
                                 IRootFolderService rootFolderService,
                                 IEngineControlService engineControlService,
                                 IHttpClient httpClient,
                                 IManageCommandQueue commandQueueManager,
                                 ICacheManager cacheManager,
                                 Logger logger)
        {
            _indexerFactory = indexerFactory;
            _indexerQueryService = indexerQueryService;
            _rootFolderService = rootFolderService;
            _engineControlService = engineControlService;
            _httpClient = httpClient;
            _commandQueueManager = commandQueueManager;
            _releases = cacheManager.GetCache<TorrentInfo>(GetType(), "releases");
            _logger = logger;
        }

        public static string CacheKey(int indexerId, string guid)
        {
            return $"{indexerId}_{guid}";
        }

        public async Task<List<GameRelease>> Search(string query, string platformKey)
        {
            var platform = GetPlatform(platformKey);
            var criteria = new FreeTextSearchCriteria { Query = query?.Trim(), Categories = platform.SearchCategories.ToList() };

            if (criteria.Query.IsNullOrWhiteSpace())
            {
                return new List<GameRelease>();
            }

            // Torrents only: the built-in engine downloads them.
            var indexers = _indexerFactory.InteractiveSearchEnabled().Where(i => i.Protocol == DownloadProtocol.Torrent).ToList();

            _logger.Info("Searching {0} indexer(s) for {1} games: {2}", indexers.Count, platform.Name, criteria.Query);

            var batch = await Task.WhenAll(indexers.Select(i => Fetch(i, criteria)));

            var releases = batch.SelectMany(r => r)
                .OfType<TorrentInfo>()
                .GroupBy(r => r.Guid)
                .Select(g => g.First())
                .ToList();

            foreach (var release in releases)
            {
                _releases.Set(CacheKey(release.IndexerId, release.Guid), release, ReleaseLifetime);
            }

            return releases
                .OrderByDescending(r => r.Seeders ?? -1)
                .ThenByDescending(r => r.PublishDate)
                .Select(r => new GameRelease
                {
                    Guid = r.Guid,
                    Title = r.Title,
                    Size = r.Size,
                    Seeders = r.Seeders,
                    Leechers = r.Peers.HasValue && r.Seeders.HasValue ? Math.Max(0, r.Peers.Value - r.Seeders.Value) : null,
                    IndexerId = r.IndexerId,
                    Indexer = r.Indexer,
                    PublishDate = r.PublishDate,
                    InfoUrl = r.InfoUrl
                })
                .ToList();
        }

        public async Task<string> Grab(int indexerId, string guid, string platformKey, int rootFolderId)
        {
            var platform = GetPlatform(platformKey);
            var rootFolder = _rootFolderService.All().FirstOrDefault(r => r.Id == rootFolderId);

            if (rootFolder == null || rootFolder.Library != LibraryType.Games)
            {
                throw new GameSearchException("Choose one of the Games root folders.");
            }

            var release = _releases.Find(CacheKey(indexerId, guid)) ??
                          throw new GameSearchException("That release is no longer known; search again.");

            var savePath = Path.Combine(rootFolder.Path, platform.FolderName);

            var (magnet, torrentFile) = await GetTorrent(release);

            var id = torrentFile != null
                ? _engineControlService.AddGame(null, FileNameBuilder.CleanFileName(release.Title) + ".torrent", torrentFile, savePath)
                : _engineControlService.AddGame(magnet, null, null, savePath);

            _logger.Info("Grabbed '{0}' from {1} for {2}, downloading into '{3}'", release.Title, release.Indexer, platform.Name, savePath);

            return id;
        }

        // Once a game download finishes, the Games library is scanned so the game shows up.
        public void Handle(TrackedDownloadRefreshedEvent message)
        {
            var finished = message.TrackedDownloads
                .Where(t => t.DownloadItem is { IsGame: true, Status: Download.DownloadItemStatus.Completed })
                .Select(t => t.DownloadItem.DownloadId)
                .ToList();

            bool scan;

            lock (_finished)
            {
                scan = finished.Any(id => _finished.Add(id));
            }

            if (scan)
            {
                _logger.Info("A game download has finished; scanning the Games library");
                _commandQueueManager.Push(new ScanGamesCommand());
            }
        }

        private static GamePlatform GetPlatform(string platformKey)
        {
            return GamePlatforms.Get(platformKey) ?? throw new GameSearchException($"'{platformKey}' isn't a platform Cinnabarr knows.");
        }

        private async Task<IList<ReleaseInfo>> Fetch(IIndexer indexer, FreeTextSearchCriteria criteria)
        {
            try
            {
                return await _indexerQueryService.Track(indexer, IndexerQuerySource.Search, criteria.ToString(), () => indexer.Fetch(criteria));
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error while searching {0} for {1}", indexer.Definition.Name, criteria);
            }

            return Array.Empty<ReleaseInfo>();
        }

        // The release's .torrent file, or else its magnet link.
        private async Task<(string Magnet, byte[] TorrentFile)> GetTorrent(TorrentInfo release)
        {
            if (release.DownloadUrl.IsNullOrWhiteSpace() || release.DownloadUrl.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase))
            {
                var magnet = release.DownloadUrl.IsNotNullOrWhiteSpace() ? release.DownloadUrl : release.MagnetUrl;

                return magnet.IsNotNullOrWhiteSpace() ? (magnet, null) : throw new GameSearchException("The release has no download link.");
            }

            var indexer = _indexerFactory.GetInstance(_indexerFactory.Get(release.IndexerId));
            byte[] data;

            try
            {
                if (indexer is IIndexerFileDownloader downloader)
                {
                    data = await downloader.DownloadTorrentFile(release.DownloadUrl);
                }
                else
                {
                    var request = indexer.GetDownloadRequest(release.DownloadUrl) ?? new HttpRequest(release.DownloadUrl);
                    request.Headers.Accept = "application/x-bittorrent";
                    request.AllowAutoRedirect = false;

                    var response = await _httpClient.GetAsync(request);

                    // An indexer may redirect to the magnet link, or to where the file is.
                    if (response.HasHttpRedirect)
                    {
                        var location = response.Headers.GetSingleValue("Location") ?? throw new GameSearchException("The indexer redirected without a location.");

                        if (location.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase))
                        {
                            return (location, null);
                        }

                        request.Url += new HttpUri(location);
                        request.AllowAutoRedirect = true;
                        response = await _httpClient.GetAsync(request);
                    }

                    data = response.ResponseData;
                }
            }
            catch (Exception ex) when (release.MagnetUrl.IsNotNullOrWhiteSpace())
            {
                _logger.Debug(ex, "Downloading the torrent for '{0}' failed; using its magnet link", release.Title);

                return (release.MagnetUrl, null);
            }
            catch (Exception ex)
            {
                throw new GameSearchException("Downloading the torrent failed: " + ex.Message, ex);
            }

            // The indexer engine hands a magnet link back as text.
            if (data != null && data.Length > 7 && Encoding.ASCII.GetString(data, 0, 7).Equals("magnet:", StringComparison.OrdinalIgnoreCase))
            {
                return (Encoding.UTF8.GetString(data).Trim(), null);
            }

            if (data == null || data.Length == 0)
            {
                throw new GameSearchException("The indexer sent an empty torrent.");
            }

            return (null, data);
        }
    }
}
