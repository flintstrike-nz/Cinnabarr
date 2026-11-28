using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.Engine;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Search;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Engine;
using NzbDrone.Core.Indexers.History;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;
using EngineBasicCriteria = NzbDrone.Core.IndexerEngine.IndexerSearch.Definitions.BasicSearchCriteria;
using IndexerCapabilities = NzbDrone.Core.IndexerEngine.Indexers.IndexerCapabilities;
using SearchParam = NzbDrone.Core.IndexerEngine.Indexers.SearchParam;

namespace NzbDrone.Core.Test.GamesTests
{
    [TestFixture]
    public class GamePlatformSearchFixture
    {
        [Test]
        public void every_platform_has_search_categories_and_a_folder_the_scanner_recognises()
        {
            foreach (var platform in GamePlatforms.All)
            {
                platform.SearchCategories.Should().NotBeEmpty(platform.Key);
                platform.SearchCategories.Should().OnlyContain(c => c >= 1000 && c < 2000, platform.Key);
                platform.FolderNames.Should().Contain(GamePlatforms.Normalise(platform.FolderName), platform.Key);
            }
        }

        [TestCase("wii", 1030)]
        [TestCase("wiiu", 1130)]
        [TestCase("snes", 1000)]
        public void should_search_the_platforms_own_category_first(string key, int category)
        {
            GamePlatforms.Get(key).SearchCategories.First().Should().Be(category);
        }

        [TestCase("Game (USA).sfc", true)]
        [TestCase("Disc/Game (Track 01).bin", true)]
        [TestCase("Game.cue", true)]
        [TestCase("Game.chd", true)]
        [TestCase("Game.zip", true)]
        [TestCase("Game.iso.exe", false)]
        [TestCase("readme.txt", false)]
        [TestCase("trailer.mkv", false)]
        [TestCase("noextension", false)]
        public void game_file_whitelist(string name, bool wanted)
        {
            GameFileWhitelist.IsWanted(name).Should().Be(wanted);
        }

        [Test]
        public void free_text_search_passes_its_categories_to_the_indexer()
        {
            var tiers = EngineSearchCriteriaMapper.Map(new FreeTextSearchCriteria { Query = "zelda", Categories = new List<int> { 1000, 1090 } },
                new IndexerCapabilities { SearchParams = new List<SearchParam> { SearchParam.Q } });

            var query = tiers.Should().ContainSingle().Which.Should().ContainSingle().Which.Should().BeOfType<EngineBasicCriteria>().Subject;
            query.SearchTerm.Should().Be("zelda");
            query.Categories.Should().Equal(1000, 1090);
        }

        [Test]
        public void free_text_search_without_categories_searches_every_category()
        {
            var tiers = EngineSearchCriteriaMapper.Map(new FreeTextSearchCriteria { Query = "zelda" },
                new IndexerCapabilities { SearchParams = new List<SearchParam> { SearchParam.Q } });

            tiers.Single().Single().As<EngineBasicCriteria>().Categories.Should().BeEmpty();
        }
    }

    [TestFixture]
    public class GameSearchServiceFixture : CoreTest<GameSearchService>
    {
        private Mock<IIndexer> _indexer;
        private Mock<IIndexer> _usenet;
        private FreeTextSearchCriteria _criteria;

        [SetUp]
        public void SetUp()
        {
            Mocker.SetConstant<ICacheManager>(Mocker.Resolve<CacheManager>());

            _indexer = new Mock<IIndexer>();
            _indexer.SetupGet(i => i.Definition).Returns(new IndexerDefinition { Id = 1, Name = "Tracker" });
            _indexer.SetupGet(i => i.Protocol).Returns(DownloadProtocol.Torrent);
            _indexer.Setup(i => i.Fetch(It.IsAny<FreeTextSearchCriteria>()))
                    .Callback<FreeTextSearchCriteria>(c => _criteria = c)
                    .ReturnsAsync(new List<ReleaseInfo>
                    {
                        Release("a", 3, "magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567"),
                        Release("b", 40, "magnet:?xt=urn:btih:abcdef0123456789abcdef0123456789abcdef01"),
                        Release("a", 3, "magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567"),
                        Release("c", null, null)
                    });

            _usenet = new Mock<IIndexer>();
            _usenet.SetupGet(i => i.Definition).Returns(new IndexerDefinition { Id = 2 });
            _usenet.SetupGet(i => i.Protocol).Returns(DownloadProtocol.Usenet);

            Mocker.GetMock<IIndexerFactory>().Setup(f => f.InteractiveSearchEnabled(true)).Returns(new List<IIndexer> { _indexer.Object, _usenet.Object });

            Mocker.GetMock<IIndexerQueryService>()
                  .Setup(s => s.Track(It.IsAny<IIndexer>(), It.IsAny<IndexerQuerySource>(), It.IsAny<string>(), It.IsAny<Func<Task<IList<ReleaseInfo>>>>()))
                  .Returns<IIndexer, IndexerQuerySource, string, Func<Task<IList<ReleaseInfo>>>>((_, _, _, fetch) => fetch());

            Mocker.GetMock<IRootFolderService>().Setup(s => s.All()).Returns(new List<RootFolder>
            {
                new RootFolder { Id = 1, Path = "/tv".AsOsAgnostic(), Library = LibraryType.Series },
                new RootFolder { Id = 5, Path = "/games".AsOsAgnostic(), Library = LibraryType.Games }
            });

            Mocker.GetMock<IEngineControlService>()
                  .Setup(s => s.AddGame(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string>()))
                  .Returns("ABCDEF0123456789ABCDEF0123456789ABCDEF01");
        }

        private static TorrentInfo Release(string guid, int? seeders, string magnet)
        {
            return new TorrentInfo { Guid = guid, Title = "Game " + guid, IndexerId = 1, Indexer = "Tracker", Seeders = seeders, Peers = seeders + 2, DownloadUrl = magnet, PublishDate = DateTime.UtcNow };
        }

        [Test]
        public async Task should_search_torrent_indexers_in_the_platforms_categories()
        {
            var releases = await Subject.Search(" zelda ", "snes");

            _criteria.Query.Should().Be("zelda");
            _criteria.Categories.Should().Equal(GamePlatforms.Get("snes").SearchCategories);
            _usenet.Verify(i => i.Fetch(It.IsAny<FreeTextSearchCriteria>()), Times.Never());

            releases.Select(r => r.Guid).Should().Equal("b", "a", "c");
            releases.First().Leechers.Should().Be(2);
        }

        [Test]
        public void should_refuse_an_unknown_platform()
        {
            Assert.ThrowsAsync<GameSearchException>(() => Subject.Search("zelda", "dreamcast"));
        }

        [Test]
        public async Task should_grab_into_the_platform_folder_of_the_games_root_folder()
        {
            await Subject.Search("zelda", "md");

            var id = await Subject.Grab(1, "b", "md", 5);

            id.Should().Be("ABCDEF0123456789ABCDEF0123456789ABCDEF01");
            Mocker.GetMock<IEngineControlService>()
                  .Verify(s => s.AddGame("magnet:?xt=urn:btih:abcdef0123456789abcdef0123456789abcdef01", null, null, Path.Combine("/games".AsOsAgnostic(), "Mega Drive")), Times.Once());
        }

        [Test]
        public async Task should_refuse_a_root_folder_that_isnt_for_games()
        {
            await Subject.Search("zelda", "md");

            Assert.ThrowsAsync<GameSearchException>(() => Subject.Grab(1, "b", "md", 1));
            Mocker.GetMock<IEngineControlService>().Verify(s => s.AddGame(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_refuse_a_release_that_wasnt_found_by_a_search()
        {
            Assert.ThrowsAsync<GameSearchException>(() => Subject.Grab(1, "b", "md", 5));
        }

        [Test]
        public async Task should_refuse_a_release_without_a_download_link()
        {
            await Subject.Search("zelda", "md");

            Assert.ThrowsAsync<GameSearchException>(() => Subject.Grab(1, "c", "md", 5));
        }

        private static TrackedDownload Tracked(string id, bool game, DownloadItemStatus status)
        {
            return new TrackedDownload { DownloadItem = new DownloadClientItem { DownloadId = id, Title = id, IsGame = game, Status = status } };
        }

        [Test]
        public void should_scan_games_once_when_a_game_download_finishes()
        {
            var downloads = new List<TrackedDownload>
            {
                Tracked("A", true, DownloadItemStatus.Downloading),
                Tracked("B", false, DownloadItemStatus.Completed)
            };

            Subject.Handle(new TrackedDownloadRefreshedEvent(downloads));
            Mocker.GetMock<IManageCommandQueue>().Verify(q => q.Push(It.IsAny<ScanGamesCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Never());

            downloads[0].DownloadItem.Status = DownloadItemStatus.Completed;
            Subject.Handle(new TrackedDownloadRefreshedEvent(downloads));
            Subject.Handle(new TrackedDownloadRefreshedEvent(downloads));

            Mocker.GetMock<IManageCommandQueue>().Verify(q => q.Push(It.IsAny<ScanGamesCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Once());
        }
    }
}
