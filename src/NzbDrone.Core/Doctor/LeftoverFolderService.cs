using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Movies;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Doctor
{
    public class LeftoverFolderHit
    {
        public DoctorMediaType MediaType { get; set; }
        public int ItemId { get; set; }
        public LeftoverFolder Folder { get; set; }
    }

    public interface ILeftoverFolderService
    {
        List<LeftoverFolderHit> FindAll();

        // Checked again just before a folder is deleted: nothing may have changed since it was flagged.
        bool IsStillLeftover(DoctorMediaType mediaType, int itemId, string path);

        bool Exists(string path);
        List<string> ListFileNames(string path, int max);
        void Delete(string path);
    }

    public class LeftoverFolderService : ILeftoverFolderService
    {
        private const int MaxDepth = 8;

        // Nothing in a folder may have changed for this long, so an import or download that is still going is left alone.
        private static readonly TimeSpan QuietFor = TimeSpan.FromHours(48);

        private readonly ISeriesService _seriesService;
        private readonly IMovieService _movieService;
        private readonly IDiskProvider _diskProvider;
        private readonly IRecycleBinProvider _recycleBinProvider;
        private readonly Logger _logger;

        public LeftoverFolderService(ISeriesService seriesService,
                                     IMovieService movieService,
                                     IDiskProvider diskProvider,
                                     IRecycleBinProvider recycleBinProvider,
                                     Logger logger)
        {
            _seriesService = seriesService;
            _movieService = movieService;
            _diskProvider = diskProvider;
            _recycleBinProvider = recycleBinProvider;
            _logger = logger;
        }

        public List<LeftoverFolderHit> FindAll()
        {
            var hits = new List<LeftoverFolderHit>();

            foreach (var series in _seriesService.GetAllSeries())
            {
                hits.AddRange(Find(DoctorMediaType.SeriesFolder, series.Id, series.Path));
            }

            foreach (var movie in _movieService.GetAllMovies())
            {
                hits.AddRange(Find(DoctorMediaType.MovieFolder, movie.Id, movie.Path));
            }

            return hits;
        }

        public bool IsStillLeftover(DoctorMediaType mediaType, int itemId, string path)
        {
            var root = mediaType == DoctorMediaType.SeriesFolder ? _seriesService.GetSeries(itemId)?.Path : _movieService.GetMovie(itemId)?.Path;

            return Find(mediaType, itemId, root).Any(h => string.Equals(h.Folder.Path, path, StringComparison.Ordinal));
        }

        public bool Exists(string path) => _diskProvider.FolderExists(path);

        public List<string> ListFileNames(string path, int max)
        {
            if (!_diskProvider.FolderExists(path))
            {
                return new List<string>();
            }

            return _diskProvider.GetFiles(path, true).Select(f => Path.GetRelativePath(path, f)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).Take(max).ToList();
        }

        public void Delete(string path)
        {
            _recycleBinProvider.DeleteFolder(path);
        }

        private IEnumerable<LeftoverFolderHit> Find(DoctorMediaType mediaType, int itemId, string root)
        {
            if (string.IsNullOrWhiteSpace(root) || !_diskProvider.FolderExists(root))
            {
                return Enumerable.Empty<LeftoverFolderHit>();
            }

            try
            {
                return LeftoverFolderRules.Find(Build(root, 0), DateTime.UtcNow, QuietFor)
                                          .Select(f => new LeftoverFolderHit { MediaType = mediaType, ItemId = itemId, Folder = f })
                                          .ToList();
            }
            catch (Exception ex)
            {
                // An unreadable folder (a drive that went away) must never look like a folder full of leftovers.
                _logger.Warn(ex, "Doctor could not look through '{0}'", root);
                return Enumerable.Empty<LeftoverFolderHit>();
            }
        }

        private FolderNode Build(string path, int depth)
        {
            var node = new FolderNode { Name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), Path = path };

            foreach (var file in _diskProvider.GetFiles(path, false))
            {
                node.Files.Add(new FileNode { Name = Path.GetFileName(file), LastWrite = _diskProvider.FileGetLastWrite(file), Size = _diskProvider.GetFileSize(file) });
            }

            // Beyond the depth limit a folder is treated as holding something unknown, which keeps it.
            foreach (var folder in _diskProvider.GetDirectories(path))
            {
                node.Folders.Add(depth >= MaxDepth
                    ? new FolderNode { Name = Path.GetFileName(folder), Path = folder, Files = new List<FileNode> { new FileNode { Name = "unknown.bin", LastWrite = DateTime.UtcNow } } }
                    : Build(folder, depth + 1));
            }

            return node;
        }
    }
}
