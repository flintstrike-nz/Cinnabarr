using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Core.Download.Engine;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Reorganise
{
    public class LooseFileMatch
    {
        public Series Series { get; set; }
        public List<Episode> Episodes { get; set; }

        // How it was found, for the log.
        public string How { get; set; }
    }

    public interface ILooseFileIdentifier
    {
        // Which series and episodes a file is, when its name alone doesn't say. Null when it can't be told.
        LooseFileMatch Identify(string path);
    }

    /// <summary>
    /// For a file in a library root whose name doesn't match a series. In order: the grab that brought it (Cinnabarr
    /// knows which series and episodes a download was for); the series name followed by an episode title, which is how
    /// a special is often named; the season and episode numbers together with an episode title, for a name that
    /// leaves the series out. Each match has to be the only one, or nothing is guessed.
    /// </summary>
    public class LooseFileIdentifier : ILooseFileIdentifier
    {
        // An episode title shorter than this is too common to tell episodes apart by.
        private const int MinimumTitleLength = 5;

        // A release group in brackets in front: "[group] S03E12 Title".
        private static readonly Regex LeadingTag = new Regex(@"^\s*\[[^\]]*\]\s*", RegexOptions.Compiled);

        private readonly IEngineLinkService _engineLinkService;
        private readonly ISeriesService _seriesService;
        private readonly IEpisodeService _episodeService;

        public LooseFileIdentifier(IEngineLinkService engineLinkService, ISeriesService seriesService, IEpisodeService episodeService)
        {
            _engineLinkService = engineLinkService;
            _seriesService = seriesService;
            _episodeService = episodeService;
        }

        public LooseFileMatch Identify(string path)
        {
            var name = Path.GetFileNameWithoutExtension(path);

            return FromGrab(name) ?? FromSeriesAndTitle(name) ?? FromNumbersAndTitle(name, path);
        }

        private LooseFileMatch FromGrab(string name)
        {
            foreach (var link in _engineLinkService.GetAll().Values.Where(l => l.TvdbId > 0 && l.Files != null))
            {
                foreach (var file in link.Files.Where(f => !f.IsSubtitle && Is(f, name)))
                {
                    var series = _seriesService.FindByTvdbId(link.TvdbId);
                    var wanted = file.Episodes.Any() ? file.Episodes : link.Episodes;
                    var episodes = series == null
                        ? new List<Episode>()
                        : wanted.Select(e => _episodeService.FindEpisode(series.Id, e.SeasonNumber, e.EpisodeNumber)).Where(e => e != null).ToList();

                    if (episodes.Any())
                    {
                        return new LooseFileMatch { Series = series, Episodes = episodes, How = "the download it came from" };
                    }
                }
            }

            return null;
        }

        private static bool Is(EngineLinkFile file, string name)
        {
            return new[] { file.OriginalName, file.SceneName, file.FinalPath, file.PendingPath }
                .Where(n => !string.IsNullOrEmpty(n))
                .Select(NameOf)
                .Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        }

        // The file name without its extension, but only when it really is a video or subtitle extension: a release name
        // such as "Show.S01E01.Title" has dots of its own, and the last part of it is not an extension.
        private static string NameOf(string path)
        {
            var file = Path.GetFileName(path.TrimEnd('/', '\\'));
            var extension = Path.GetExtension(file);

            return MediaFileExtensions.Extensions.Contains(extension) || extension.Equals(".srt", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileNameWithoutExtension(file)
                : file;
        }

        private LooseFileMatch FromSeriesAndTitle(string name)
        {
            var stripped = LeadingTag.Replace(name, string.Empty);
            var clean = Plain(stripped);
            var best = _seriesService.GetAllSeries()
                .Select(s => new { Series = s, Length = Names(s).Where(n => n.Length >= 3 && clean.StartsWith(n, StringComparison.Ordinal)).Select(n => n.Length).DefaultIfEmpty(0).Max() })
                .Where(s => s.Length > 0)
                .GroupBy(s => s.Length)
                .OrderByDescending(g => g.Key)
                .FirstOrDefault();

            // Two series that start the name equally are no answer.
            if (best == null || best.Count() != 1)
            {
                return null;
            }

            var series = best.Single().Series;
            var rest = clean.Substring(best.Key);
            var matches = _episodeService.GetEpisodeBySeries(series.Id)
                .Select(e => new { Episode = e, Title = Plain(e.Title) })
                .Where(e => e.Title.Length >= MinimumTitleLength && rest.StartsWith(e.Title, StringComparison.Ordinal))
                .GroupBy(e => e.Title.Length)
                .OrderByDescending(g => g.Key)
                .FirstOrDefault();

            return matches != null && matches.Count() == 1
                ? new LooseFileMatch { Series = series, Episodes = new List<Episode> { matches.Single().Episode }, How = "the series name and the episode title" }
                : null;
        }

        private LooseFileMatch FromNumbersAndTitle(string name, string path)
        {
            var parsed = Parser.Parser.ParsePath(path);

            if (parsed == null || parsed.SeasonNumbers.Count != 1 || parsed.EpisodeNumbers.Length == 0)
            {
                return null;
            }

            var clean = Plain(name);
            var found = new List<LooseFileMatch>();

            foreach (var series in _seriesService.GetAllSeries())
            {
                var episodes = parsed.EpisodeNumbers.Select(n => _episodeService.FindEpisode(series.Id, parsed.SeasonNumbers[0], n)).Where(e => e != null).ToList();
                var title = Plain(episodes.FirstOrDefault()?.Title);

                if (episodes.Any() && title.Length >= MinimumTitleLength + 1 && clean.Contains(title, StringComparison.Ordinal))
                {
                    found.Add(new LooseFileMatch { Series = series, Episodes = episodes, How = "the season, episode and episode title" });
                }
            }

            return found.Count == 1 ? found[0] : null;
        }

        // Letters and digits only, lower case. Not CleanSeriesTitle, which drops "the" inside a name but keeps it at the
        // start, so the same words clean differently as an episode title and inside a file name.
        private static string Plain(string text)
        {
            return new string((text ?? string.Empty).ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        }

        private static IEnumerable<string> Names(Series series)
        {
            return new[] { series.CleanTitle, series.CleanOriginalTitle, Plain(series.Title), Plain(series.OriginalTitle) }
                .Concat(series.CleanAliases ?? new List<string>())
                .Concat((series.Aliases ?? new List<string>()).Select(Plain))
                .Where(n => !string.IsNullOrEmpty(n))
                .Distinct();
        }
    }
}
