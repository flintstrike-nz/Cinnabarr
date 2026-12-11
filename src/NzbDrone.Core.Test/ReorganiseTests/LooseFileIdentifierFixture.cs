using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Download.Engine;
using NzbDrone.Core.Reorganise;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.ReorganiseTests
{
    [TestFixture]
    public class LooseFileIdentifierFixture : CoreTest<LooseFileIdentifier>
    {
        private Series _venture;
        private Series _other;
        private Episode _quymn;
        private Episode _special;
        private Episode _slays;

        [SetUp]
        public void Setup()
        {
            _venture = new Series { Id = 1, Title = "The Venture Bros.", TvdbId = 10, CleanTitle = "theventurebros", CleanOriginalTitle = "theventurebros" };
            _other = new Series { Id = 2, Title = "Another Show", TvdbId = 11, CleanTitle = "anothershow", CleanOriginalTitle = "anothershow" };

            _quymn = new Episode { Id = 11, SeriesId = 1, SeasonNumber = 3, EpisodeNumber = 6, Title = "Dr. Quymn, Medicine Woman" };
            _special = new Episode { Id = 12, SeriesId = 1, SeasonNumber = 0, EpisodeNumber = 1, Title = "Radiant Is the Blood of the Baboon Heart" };
            _slays = new Episode { Id = 13, SeriesId = 1, SeasonNumber = 3, EpisodeNumber = 12, Title = "The Family That Slays Together, Stays Together (Part I)" };

            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(new List<Series> { _venture, _other });
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByTvdbId(10)).Returns(_venture);
            Mocker.GetMock<IEpisodeService>().Setup(s => s.GetEpisodeBySeries(1)).Returns(new List<Episode> { _quymn, _special, _slays });
            Mocker.GetMock<IEpisodeService>().Setup(s => s.GetEpisodeBySeries(2)).Returns(new List<Episode>());
            Mocker.GetMock<IEpisodeService>().Setup(s => s.FindEpisode(1, 3, 6)).Returns(_quymn);
            Mocker.GetMock<IEpisodeService>().Setup(s => s.FindEpisode(1, 3, 12)).Returns(_slays);
            Mocker.GetMock<IEpisodeService>().Setup(s => s.FindEpisode(1, 0, 1)).Returns(_special);
            Mocker.GetMock<IEngineLinkService>().Setup(s => s.GetAll()).Returns(new Dictionary<string, EngineLink>());
        }

        [Test]
        public void should_find_a_special_by_the_series_name_followed_by_its_episode_title()
        {
            var match = Subject.Identify("/tv/The.Venture.Bros.Radiant.is.the.Blood.of.the.Baboon.Heart.2023.1080p.AMZN.WEB-DL.DDP5.1.H.264-WINX.mkv");

            match.Series.Id.Should().Be(1);
            match.Episodes.Should().ContainSingle().Which.Id.Should().Be(12);
        }

        [Test]
        public void should_find_an_episode_by_its_numbers_and_title_when_the_name_has_no_series()
        {
            var match = Subject.Identify("/tv/[pseudo] S03E12 The Family That Slays Together, Stays Together (Part I) [1080p] [h.265].mkv");

            match.Series.Id.Should().Be(1);
            match.Episodes.Should().ContainSingle().Which.Id.Should().Be(13);
        }

        [Test]
        public void should_find_the_episode_a_file_was_downloaded_for()
        {
            Mocker.GetMock<IEngineLinkService>().Setup(s => s.GetAll()).Returns(new Dictionary<string, EngineLink>
            {
                {
                    "A1",
                    new EngineLink
                    {
                        TvdbId = 10,
                        Episodes = new List<EngineLinkEpisode> { new EngineLinkEpisode { SeasonNumber = 3, EpisodeNumber = 6 } },
                        Files = new List<EngineLinkFile> { new EngineLinkFile { OriginalName = "Mystery.Release.Name", Episodes = new List<EngineLinkEpisode>() } }
                    }
                }
            });

            var match = Subject.Identify("/tv/Mystery.Release.Name.mkv");

            match.Series.Id.Should().Be(1);
            match.Episodes.Should().ContainSingle().Which.Id.Should().Be(11);
            match.How.Should().Contain("download");
        }

        [Test]
        public void should_not_guess_a_file_that_matches_nothing()
        {
            Subject.Identify("/tv/Completely.Unknown.Thing.mkv").Should().BeNull();
        }

        [Test]
        public void should_not_guess_when_an_episode_title_is_too_short_to_tell_episodes_apart()
        {
            Mocker.GetMock<IEpisodeService>().Setup(s => s.GetEpisodeBySeries(1)).Returns(new List<Episode> { new Episode { Id = 20, SeriesId = 1, SeasonNumber = 1, EpisodeNumber = 1, Title = "Pilot" }, new Episode { Id = 21, SeriesId = 1, SeasonNumber = 1, EpisodeNumber = 2, Title = "Hi" } });

            Subject.Identify("/tv/The.Venture.Bros.Hi.2020.mkv").Should().BeNull();
        }

        [Test]
        public void should_not_guess_between_two_series_that_both_have_that_episode()
        {
            Mocker.GetMock<IEpisodeService>().Setup(s => s.FindEpisode(2, 3, 12)).Returns(new Episode { Id = 99, SeriesId = 2, SeasonNumber = 3, EpisodeNumber = 12, Title = "The Family That Slays Together, Stays Together (Part I)" });

            Subject.Identify("/tv/[pseudo] S03E12 The Family That Slays Together, Stays Together (Part I) [1080p] [h.265].mkv").Should().BeNull();
        }
    }
}
