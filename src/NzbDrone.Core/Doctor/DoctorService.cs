using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Movies;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Doctor
{
    public interface IDoctorService
    {
        List<DoctorFlag> GetFlags();
        int Scan();
        void Recover(int flagId, bool keepBoth);
        void Delete(int flagId);
        int DeleteExpired();
        List<string> DescribeFolder(DoctorFlag flag);
    }

    public class DoctorService : IDoctorService, IExecute<DoctorCommand>
    {
        private readonly IDoctorFlagRepository _flags;
        private readonly ISeriesService _seriesService;
        private readonly IMovieService _movieService;
        private readonly IMediaFileService _episodeFileService;
        private readonly IMovieFileService _movieFileService;
        private readonly IDeleteMediaFiles _deleteEpisodeFiles;
        private readonly IDeleteMovieFiles _deleteMovieFiles;
        private readonly IConfigService _configService;
        private readonly ILeftoverFolderService _leftoverFolders;
        private readonly Logger _logger;

        public DoctorService(IDoctorFlagRepository flags,
                             ISeriesService seriesService,
                             IMovieService movieService,
                             IMediaFileService episodeFileService,
                             IMovieFileService movieFileService,
                             IDeleteMediaFiles deleteEpisodeFiles,
                             IDeleteMovieFiles deleteMovieFiles,
                             IConfigService configService,
                             ILeftoverFolderService leftoverFolders,
                             Logger logger)
        {
            _flags = flags;
            _seriesService = seriesService;
            _movieService = movieService;
            _episodeFileService = episodeFileService;
            _movieFileService = movieFileService;
            _deleteEpisodeFiles = deleteEpisodeFiles;
            _deleteMovieFiles = deleteMovieFiles;
            _configService = configService;
            _leftoverFolders = leftoverFolders;
            _logger = logger;
        }

        public List<DoctorFlag> GetFlags()
        {
            return _flags.All().Where(f => f.State == DoctorFlagState.Flagged).OrderBy(f => f.FlaggedAt).ToList();
        }

        public int Scan()
        {
            var candidates = new List<DoctorCandidate>();
            var existing = _flags.All().Where(IsFileFlag).ToList();
            var protectedFiles = existing.Where(f => f.State == DoctorFlagState.Recovered)
                                         .Select(f => (f.MediaType, f.FileId))
                                         .ToHashSet();

            foreach (var series in _seriesService.GetAllSeries())
            {
                foreach (var file in _episodeFileService.GetFilesBySeries(series.Id))
                {
                    var episodeIds = file.Episodes.Value.Select(e => e.Id).OrderBy(i => i).ToList();

                    if (episodeIds.Empty())
                    {
                        continue;
                    }

                    candidates.Add(new DoctorCandidate
                    {
                        MediaType = DoctorMediaType.Series,
                        ItemId = series.Id,
                        GroupKey = string.Join(",", episodeIds),
                        FileId = file.Id,
                        Size = file.Size,
                        DateAdded = file.DateAdded,
                        Quality = file.Quality,
                        MediaInfo = file.MediaInfo,
                        IsProtected = protectedFiles.Contains((DoctorMediaType.Series, file.Id))
                    });
                }
            }

            foreach (var movie in _movieService.GetAllMovies())
            {
                foreach (var file in _movieFileService.GetFilesByMovie(movie.Id))
                {
                    candidates.Add(new DoctorCandidate
                    {
                        MediaType = DoctorMediaType.Movie,
                        ItemId = movie.Id,
                        GroupKey = "movie",
                        FileId = file.Id,
                        Size = file.Size,
                        DateAdded = file.DateAdded,
                        Quality = file.Quality,
                        MediaInfo = file.MediaInfo,
                        IsProtected = protectedFiles.Contains((DoctorMediaType.Movie, file.Id))
                    });
                }
            }

            var duplicates = DoctorAnalyzer.FindDuplicates(candidates);
            var liveFiles = candidates.Select(c => (c.MediaType, c.FileId)).ToHashSet();
            var current = duplicates.Select(d => (d.Worse.MediaType, d.Worse.FileId)).ToHashSet();
            var now = DateTime.UtcNow;

            // Forget flags that no longer apply: the copy is gone, or it is no longer a worse duplicate.
            foreach (var flag in existing)
            {
                var key = (flag.MediaType, flag.FileId);

                if (!liveFiles.Contains(key) || (flag.State == DoctorFlagState.Flagged && !current.Contains(key)))
                {
                    _flags.Delete(flag);
                }
            }

            var flagged = existing.Where(f => f.State == DoctorFlagState.Flagged).ToDictionary(f => (f.MediaType, f.FileId));
            var added = 0;

            foreach (var duplicate in duplicates)
            {
                var key = (duplicate.Worse.MediaType, duplicate.Worse.FileId);

                if (flagged.TryGetValue(key, out var flag))
                {
                    if (liveFiles.Contains(key) && (flag.KeptFileId != duplicate.Better.FileId || flag.Reason != duplicate.Reason))
                    {
                        flag.KeptFileId = duplicate.Better.FileId;
                        flag.Reason = duplicate.Reason;
                        _flags.Update(flag);
                    }

                    continue;
                }

                _flags.Insert(new DoctorFlag
                {
                    MediaType = duplicate.Worse.MediaType,
                    ItemId = duplicate.Worse.ItemId,
                    FileId = duplicate.Worse.FileId,
                    KeptFileId = duplicate.Better.FileId,
                    Reason = duplicate.Reason,
                    State = DoctorFlagState.Flagged,
                    FlaggedAt = now
                });
                added++;
            }

            _logger.Info("Doctor flagged {0} new duplicate file(s)", added);

            return added + ScanFolders();
        }

        // Keeps the file. The other copies of the same thing are flagged on the next scan, so this also works for
        // choosing the flagged copy over the one Doctor kept.
        public void Recover(int flagId, bool keepBoth)
        {
            var flag = _flags.Get(flagId);

            flag.State = DoctorFlagState.Recovered;
            _flags.Update(flag);

            // Keeping both: the other copy is protected too, so neither is flagged again.
            if (keepBoth && !_flags.GetByItem(flag.MediaType, flag.ItemId).Any(f => f.FileId == flag.KeptFileId))
            {
                _flags.Insert(new DoctorFlag
                {
                    MediaType = flag.MediaType,
                    ItemId = flag.ItemId,
                    FileId = flag.KeptFileId,
                    KeptFileId = flag.FileId,
                    Reason = "Kept by you",
                    State = DoctorFlagState.Recovered,
                    FlaggedAt = DateTime.UtcNow
                });
            }

            Scan();
        }

        public void Delete(int flagId)
        {
            var flag = _flags.Get(flagId);

            if (!IsFileFlag(flag))
            {
                DeleteFolder(flag);
                return;
            }

            if (flag.MediaType == DoctorMediaType.Series)
            {
                var file = _episodeFileService.Get(flag.FileId);
                _deleteEpisodeFiles.DeleteEpisodeFile(_seriesService.GetSeries(file.SeriesId), file);
            }
            else
            {
                var file = _movieFileService.GetMovie(flag.FileId);
                _deleteMovieFiles.DeleteMovieFile(_movieService.GetMovie(file.MovieId), file);
            }

            _flags.Delete(flag);
        }

        public int DeleteExpired()
        {
            var cutoff = DateTime.UtcNow.AddDays(-Math.Max(1, _configService.DoctorRetentionDays));
            var deleted = 0;

            foreach (var flag in GetFlags().Where(f => f.FlaggedAt <= cutoff))
            {
                try
                {
                    Delete(flag.Id);
                    deleted++;
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Doctor could not delete flagged file {0}", flag.FileId);
                }
            }

            return deleted;
        }

        private static bool IsFileFlag(DoctorFlag flag) => flag.MediaType is DoctorMediaType.Series or DoctorMediaType.Movie;

        public List<string> DescribeFolder(DoctorFlag flag) => _leftoverFolders.ListFileNames(flag.Path, 12);

        // Folders with no video in them, only extras: flagged for review and deleted after the retention period like a worse copy.
        private int ScanFolders()
        {
            var existing = _flags.All().Where(f => !IsFileFlag(f)).ToList();
            var hits = _leftoverFolders.FindAll();
            var current = hits.Select(h => h.Folder.Path).ToHashSet(StringComparer.Ordinal);
            var known = existing.Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
            var added = 0;

            foreach (var flag in existing)
            {
                var gone = flag.State == DoctorFlagState.Recovered ? !_leftoverFolders.Exists(flag.Path) : !current.Contains(flag.Path);

                if (gone)
                {
                    _flags.Delete(flag);
                }
            }

            foreach (var hit in hits.Where(h => !known.Contains(h.Folder.Path)))
            {
                var kinds = hit.Folder.FileNames.Select(n => System.IO.Path.GetExtension(n).TrimStart('.').ToLowerInvariant()).Where(e => e.Length > 0).Distinct().Take(6);

                _flags.Insert(new DoctorFlag
                {
                    MediaType = hit.MediaType,
                    ItemId = hit.ItemId,
                    Path = hit.Folder.Path,
                    Reason = $"No video here, only {hit.Folder.FileNames.Count} extra file(s) ({string.Join(", ", kinds)})",
                    State = DoctorFlagState.Flagged,
                    FlaggedAt = DateTime.UtcNow
                });
                added++;
            }

            _logger.Info("Doctor flagged {0} new leftover folder(s)", added);

            return added;
        }

        private void DeleteFolder(DoctorFlag flag)
        {
            if (_leftoverFolders.IsStillLeftover(flag.MediaType, flag.ItemId, flag.Path))
            {
                _leftoverFolders.Delete(flag.Path);
            }
            else
            {
                // Something changed since it was flagged (a video appeared, or it is gone): never delete on old information.
                _logger.Info("Doctor is not deleting '{0}': it is no longer a leftover folder", flag.Path);
            }

            _flags.Delete(flag);
        }

        public void Execute(DoctorCommand message)
        {
            if (message.Trigger == CommandTrigger.Scheduled && !_configService.DoctorEnabled)
            {
                _logger.Debug("Doctor is switched off");
                return;
            }

            Scan();

            // Only the scheduled run deletes; running Doctor by hand just looks.
            if (message.Trigger == CommandTrigger.Scheduled)
            {
                DeleteExpired();
            }
        }
    }
}
