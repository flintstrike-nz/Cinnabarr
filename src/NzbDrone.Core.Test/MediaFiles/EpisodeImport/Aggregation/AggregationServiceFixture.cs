using System;
using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles.EpisodeImport.Aggregation;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation
{
    [TestFixture]
    public class AggregationServiceFixture : CoreTest<AggregationService>
    {
        private LocalEpisode _localEpisode;

        [SetUp]
        public void Setup()
        {
            _localEpisode = new LocalEpisode { Path = "/tv/Mystery.Release.Name.mkv" };
        }

        [Test]
        public void should_fail_for_a_name_that_cannot_be_parsed_when_nothing_else_says_what_it_is()
        {
            Action augment = () => Subject.Augment(_localEpisode, null);

            augment.Should().Throw<AugmentingFailedException>();
        }

        [Test]
        public void should_accept_a_name_that_cannot_be_parsed_when_the_series_and_episodes_are_known()
        {
            _localEpisode.Series = new Series { Id = 1 };
            _localEpisode.Episodes = new List<Episode> { new Episode { Id = 5, SeasonNumber = 3, EpisodeNumber = 12 } };

            Action augment = () => Subject.Augment(_localEpisode, null);

            augment.Should().NotThrow();
        }

        [Test]
        public void should_still_fail_when_only_the_series_is_known()
        {
            _localEpisode.Series = new Series { Id = 1 };
            _localEpisode.Episodes = new List<Episode>();

            Action augment = () => Subject.Augment(_localEpisode, null);

            augment.Should().Throw<AugmentingFailedException>();
        }
    }
}
