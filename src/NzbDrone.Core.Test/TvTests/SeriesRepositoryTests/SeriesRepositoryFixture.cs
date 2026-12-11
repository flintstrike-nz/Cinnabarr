using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.TvTests.SeriesRepositoryTests
{
    [TestFixture]

    public class SeriesRepositoryFixture : DbTest<SeriesRepository, Series>
    {
        [Test]
        public void should_lazyload_quality_profile()
        {
            var profile = new QualityProfile
                {
                    Items = Qualities.QualityFixture.GetDefaultQualities(Quality.Bluray1080p, Quality.DVD, Quality.HDTV720p),

                    Cutoff = Quality.Bluray1080p.Id,
                    Name = "TestProfile"
                };

            Mocker.Resolve<QualityProfileRepository>().Insert(profile);

            var series = Builder<Series>.CreateNew().BuildNew();
            series.QualityProfileId = profile.Id;

            Subject.Insert(series);

            StoredModel.QualityProfile.Should().NotBeNull();
        }

        private void GivenSeries()
        {
            var series = Builder<Series>.CreateListOfSize(2)
                .All()
                .With(a => a.Id = 0)
                .TheFirst(1)
                .With(x => x.CleanTitle = "crown")
                .TheNext(1)
                .With(x => x.CleanTitle = "crownextralong")
                .BuildList();

            Subject.InsertMany(series);
        }

        [TestCase("crow")]
        [TestCase("rownc")]
        public void should_find_no_inexact_matches(string cleanTitle)
        {
            GivenSeries();

            var found = Subject.FindByTitleInexact(cleanTitle);
            found.Should().BeEmpty();
        }

        [TestCase("crowna")]
        [TestCase("acrown")]
        [TestCase("acrowna")]
        public void should_find_one_inexact_match(string cleanTitle)
        {
            GivenSeries();

            var found = Subject.FindByTitleInexact(cleanTitle);
            found.Should().HaveCount(1);
            found.First().CleanTitle.Should().Be("crown");
        }

        [TestCase("crownextralong")]
        [TestCase("crownextralonga")]
        [TestCase("acrownextralong")]
        [TestCase("acrownextralonga")]
        public void should_find_two_inexact_matches(string cleanTitle)
        {
            GivenSeries();

            var found = Subject.FindByTitleInexact(cleanTitle);
            found.Should().HaveCount(2);
            found.Select(x => x.CleanTitle).Should().BeEquivalentTo(new[] { "crown", "crownextralong" });
        }

        private void GivenCountrySeries(params string[] cleanTitles)
        {
            var series = Builder<Series>.CreateListOfSize(cleanTitles.Length).All().With(x => x.Id = 0).BuildList();

            for (var i = 0; i < series.Count; i++)
            {
                series[i].CleanTitle = cleanTitles[i];
                series[i].CleanOriginalTitle = cleanTitles[i] + "orig";
            }

            Subject.InsertMany(series);
        }

        [Test]
        public void should_find_a_series_by_its_title_without_the_country_it_ends_with()
        {
            GivenCountrySeries("guymontgomerysguymontspellingbeenz", "othershow");

            Subject.FindByTitle("guymontgomerysguymontspellingbee").CleanTitle.Should().Be("guymontgomerysguymontspellingbeenz");
        }

        [Test]
        public void should_not_guess_between_two_countries_of_the_same_title()
        {
            GivenCountrySeries("theofficeus", "theofficeuk");

            Subject.FindByTitle("theoffice").Should().BeNull();
        }

        [Test]
        public void should_prefer_an_exact_title_over_a_country_one()
        {
            GivenCountrySeries("theoffice", "theofficeus");

            Subject.FindByTitle("theoffice").CleanTitle.Should().Be("theoffice");
        }

        [Test]
        public void should_find_nothing_for_a_title_that_is_neither_a_title_nor_an_alias()
        {
            GivenCountrySeries("theventurebros");

            Subject.FindByTitle("theventurebrothers").Should().BeNull();
        }

        [Test]
        public void should_find_a_series_by_an_alias_the_user_gave_it()
        {
            var series = Builder<Series>.CreateNew().With(x => x.Id = 0).With(x => x.CleanTitle = "theventurebros").With(x => x.CleanOriginalTitle = "theventurebrosorig").Build();
            series.Aliases = new List<string> { "The Venture Brothers", "Venture Bros" };
            Subject.Insert(series);

            Subject.FindByTitle("theventurebrothers").CleanTitle.Should().Be("theventurebros");
            Subject.FindByTitle("venturebros").CleanTitle.Should().Be("theventurebros");
            Subject.FindByTitle("theventure").Should().BeNull();
        }

        [Test]
        public void should_keep_the_cleaned_aliases_in_step_with_the_aliases()
        {
            var series = new Series { Aliases = new List<string> { "The Venture Brothers!", "  ", "The Venture Brothers" } };

            series.CleanAliases.Should().Equal("theventurebrothers");
        }
    }
}
