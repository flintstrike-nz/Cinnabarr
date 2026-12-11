using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Profiles.Qualities;

namespace NzbDrone.Core.Tv
{
    public class Series : ModelBase
    {
        private List<string> _aliases = new List<string>();

        public Series()
        {
            Images = new List<MediaCover.MediaCover>();
            Genres = new List<string>();
            Actors = new List<Actor>();
            SeasonTypes = new List<SeasonType>();
            Translations = new List<SeriesTranslation>();
            Seasons = new List<Season>();
            Tags = new HashSet<int>();
            OriginalLanguage = Language.English;
            MalIds = new HashSet<int>();
            AniListIds = new HashSet<int>();
        }

        public int TvdbId { get; set; }
        public int TvRageId { get; set; }
        public int TvMazeId { get; set; }
        public string ImdbId { get; set; }
        public int TmdbId { get; set; }
        public HashSet<int> MalIds { get; set; }
        public HashSet<int> AniListIds { get; set; }
        public string Title { get; set; }
        public string CleanTitle { get; set; }
        public string SortTitle { get; set; }
        public SeriesStatusType Status { get; set; }
        public string Overview { get; set; }
        public string AirTime { get; set; }
        public bool Monitored { get; set; }
        public NewItemMonitorTypes MonitorNewItems { get; set; }
        public int QualityProfileId { get; set; }
        public bool SeasonFolder { get; set; }
        public DateTime? LastInfoSync { get; set; }
        public int Runtime { get; set; }
        public List<MediaCover.MediaCover> Images { get; set; }
        public SeriesTypes SeriesType { get; set; }

        // Not stored. Null for the series itself; for a view of one of its extra version slots (see
        // SeriesVersionSlotService.GetView) the slot, whose profile and monitored state take the series' own place.
        public Versions.SeriesVersionSlot Slot { get; internal set; }

        public int VersionSlotId => Slot?.Id ?? 0;

        // The slot's label, for the {Version} part of file names.
        public string VersionLabel => Slot?.Label;

        public Series ShallowCopy()
        {
            return (Series)MemberwiseClone();
        }

        public string Network { get; set; }
        public bool UseSceneNumbering { get; set; }
        public string TitleSlug { get; set; }
        public string Path { get; set; }
        public string PendingPath { get; set; }
        public int Year { get; set; }
        public Ratings Ratings { get; set; }
        public List<string> Genres { get; set; }
        public List<Actor> Actors { get; set; }
        public string Certification { get; set; }
        public string RootFolderPath { get; set; }
        public DateTime Added { get; set; }
        public DateTime? FirstAired { get; set; }
        public DateTime? LastAired { get; set; }
        public LazyLoaded<QualityProfile> QualityProfile { get; set; }
        public Language Language { get; set; }
        public Language OriginalLanguage { get; set; }
        public string OriginalCountry { get; set; }
        public string OriginalTitle { get; set; }
        public string CleanOriginalTitle { get; set; }

        public string SeasonType { get; set; }
        public List<SeasonType> SeasonTypes { get; set; }
        public List<SeriesTranslation> Translations { get; set; }
        public List<Season> Seasons { get; set; }

        // Overrides the global seeding goal for this series' files (roadmap §4.10); null to use the global one.
        public Download.Engine.EngineSeedingRule SeedingRule { get; set; }
        public HashSet<int> Tags { get; set; }

        // Other names the series goes by in release names (The Venture Brothers for The Venture Bros.), entered by the user.
        // The cleaned form is what a release title is matched against; it follows the aliases by itself.
        public List<string> Aliases
        {
            get => _aliases;
            set
            {
                _aliases = value ?? new List<string>();
                CleanAliases = _aliases.Select(a => a.CleanSeriesTitle()).Where(a => a.IsNotNullOrWhiteSpace()).Distinct().ToList();
            }
        }

        public List<string> CleanAliases { get; set; } = new List<string>();
        public AddSeriesOptions AddOptions { get; set; }

        public override string ToString()
        {
            return string.Format("[{0}][{1}]", TvdbId, Title.NullSafe());
        }

        public void ApplyChanges(Series otherSeries)
        {
            TvdbId = otherSeries.TvdbId;

            // Seeding rules are set through their own endpoint, so the seasons sent here don't carry them.
            foreach (var season in otherSeries.Seasons ?? new List<Season>())
            {
                season.SeedingRule ??= Seasons?.FirstOrDefault(s => s.SeasonNumber == season.SeasonNumber)?.SeedingRule;
            }

            Seasons = otherSeries.Seasons;
            Path = otherSeries.Path;
            QualityProfileId = otherSeries.QualityProfileId;

            SeasonFolder = otherSeries.SeasonFolder;
            Monitored = otherSeries.Monitored;
            MonitorNewItems = otherSeries.MonitorNewItems;

            SeriesType = otherSeries.SeriesType;
            RootFolderPath = otherSeries.RootFolderPath;
            Tags = otherSeries.Tags;
            Aliases = otherSeries.Aliases;
            AddOptions = otherSeries.AddOptions;

            Language = otherSeries.Language;
            SeasonType = otherSeries.SeasonType;
        }
    }
}
