using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Streaming;
using NzbDrone.Core.HealthCheck.Checks;
using NzbDrone.Core.Localization;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Test.HealthCheck.Checks;

namespace NzbDrone.Core.Test.GamesTests
{
    [TestFixture]
    public class CoreDownloadFixture : CoreTest<CoreDownloadService>
    {
        private string _cores;

        [SetUp]
        public void Setup()
        {
            _cores = Path.Combine(TempFolder, "cores");
            Directory.CreateDirectory(_cores);
            Mocker.GetMock<IPlayEngine>().SetupGet(p => p.CoresFolder).Returns(_cores);
        }

        private static byte[] Zip(params (string Name, string Text)[] entries)
        {
            using var stream = new MemoryStream();

            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                foreach (var (name, text) in entries)
                {
                    using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                    writer.Write(text);
                }
            }

            return stream.ToArray();
        }

        [Test]
        public void should_know_the_cores_of_the_platform_catalog_only()
        {
            CoreDownloadService.KnownCores.Should().Contain(new[] { "snes9x", "fceumm", "genesis_plus_gx", "swanstation", "dolphin", "pcsx2", "mupen64plus_next" });
            CoreDownloadService.KnownCores.Should().OnlyHaveUniqueItems();
        }

        [Test]
        public void should_refuse_a_core_it_does_not_use()
        {
            Assert.Throws<ArgumentException>(() => Subject.Download("../../evil"));
            Subject.Find("evil").Should().BeNull();
        }

        [Test]
        public void should_take_only_the_core_out_of_the_zip()
        {
            var name = CoreDownloadService.FileName("snes9x");

            Subject.Install("snes9x", Zip(("../escape" + name, "bad"), ("readme.txt", "x"), (name, "core")));

            File.ReadAllText(Path.Combine(_cores, name)).Should().Be("core");
            Directory.GetFiles(_cores).Select(Path.GetFileName).Should().Equal(name);
            File.Exists(Path.Combine(TempFolder, "escape" + name)).Should().BeFalse();
        }

        [Test]
        public void should_refuse_a_zip_without_the_core()
        {
            Assert.Throws<InvalidDataException>(() => Subject.Install("snes9x", Zip(("other.so", "x"))));
        }

        [Test]
        public void should_report_installed_cores()
        {
            var snes9x = Path.Combine(_cores, CoreDownloadService.FileName("snes9x"));
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(snes9x)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFileSize(snes9x)).Returns(2952800);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileGetLastWrite(snes9x)).Returns(new DateTime(2026, 11, 28, 8, 0, 0, DateTimeKind.Utc));

            var all = Subject.All();

            all.Single(c => c.Name == "snes9x").Size.Should().Be(2952800);
            all.Single(c => c.Name == "snes9x").Downloaded.Should().Be(new DateTime(2026, 11, 28, 8, 0, 0, DateTimeKind.Utc));
            all.Single(c => c.Name == "snes9x").NeedsGpu.Should().BeFalse();
            all.Single(c => c.Name == "dolphin").Size.Should().BeNull();
            all.Where(c => c.NeedsGpu).Select(c => c.Name).Should().BeEquivalentTo(new[] { "mupen64plus_next", "pcsx2", "dolphin" });

            all.Single(c => c.Name == "snes9x").Installed.Should().BeTrue();
            all.Single(c => c.Name == "snes9x").Platforms.Should().Contain("snes");
            all.Single(c => c.Name == "dolphin").Platforms.Should().BeEquivalentTo(new[] { "gc", "wii" });
            all.Single(c => c.Name == "dolphin").Installed.Should().BeFalse();
        }
    }

    [TestFixture]
    public class GameStreamFixture : CoreTest<GameStreamService>
    {
        private Game _game;

        [SetUp]
        public void Setup()
        {
            _game = new Game { Id = 7, PlatformKey = "snes", Title = "Test", Path = "/games/test.sfc" };
            Mocker.GetMock<IAppFolderInfo>().SetupGet(a => a.AppDataFolder).Returns(TempFolder);
            Mocker.GetMock<IPlayEngine>().SetupGet(p => p.IsAvailable).Returns(true);
            Mocker.GetMock<IPlayEngine>().SetupGet(p => p.SaveFolder).Returns(Path.Combine(TempFolder, "saves"));
            Mocker.GetMock<ICoreDownloadService>().Setup(c => c.Find("snes9x")).Returns("/cores/snes9x_libretro.so");
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists("/games/test.sfc")).Returns(true);
            Mocker.GetMock<IPlayEngine>()
                  .Setup(p => p.StartSession(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                  .Returns(() => new PlaySessionStart { Id = "0123456789abcdef", Sdp = "v=0" });
        }

        [Test]
        public void should_explain_why_a_game_cannot_be_streamed()
        {
            Mocker.GetMock<IPlayEngine>().SetupGet(p => p.IsAvailable).Returns(false);
            Subject.GetInfo(_game).Reason.Should().Contain("cinnabarr-play");

            Mocker.GetMock<IPlayEngine>().SetupGet(p => p.IsAvailable).Returns(true);
            Mocker.GetMock<ICoreDownloadService>().Setup(c => c.Find("snes9x")).Returns((string)null);
            Subject.GetInfo(_game).Reason.Should().Contain("snes9x");

            Subject.GetInfo(new Game { PlatformKey = "wiiu", Path = "/x" }).Reason.Should().Contain("no libretro core");
        }

        [Test]
        public void should_start_with_the_core_the_platform_uses()
        {
            var started = Subject.Start(_game);

            started.SessionId.Should().Be("0123456789abcdef");
            started.Sdp.Should().Be("v=0");
            Mocker.GetMock<IPlayEngine>().Verify(p => p.StartSession("/cores/snes9x_libretro.so", "/games/test.sfc", Path.Combine(TempFolder, "saves", "7")));
            Mocker.GetMock<IPlayEngine>().Verify(p => p.PutState(It.IsAny<string>(), It.IsAny<byte[]>()), Times.Never());
        }

        [Test]
        public void should_save_the_state_on_stop_and_load_it_next_time()
        {
            Mocker.GetMock<IPlayEngine>().Setup(p => p.GetState("0123456789abcdef")).Returns(new byte[] { 1, 2, 3 });
            Mocker.GetMock<IPlayEngine>().Setup(p => p.PutState(It.IsAny<string>(), It.IsAny<byte[]>())).Returns(true);

            Subject.Start(_game);
            Subject.Stop("0123456789abcdef", true);

            File.ReadAllBytes(Subject.StatePath(_game)).Should().Equal(1, 2, 3);
            Mocker.GetMock<IPlayEngine>().Verify(p => p.StopSession("0123456789abcdef"));

            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(Subject.StatePath(_game))).Returns(true);
            Subject.Start(_game);
            Mocker.GetMock<IPlayEngine>().Verify(p => p.PutState("0123456789abcdef", It.Is<byte[]>(b => b.SequenceEqual(new byte[] { 1, 2, 3 }))));
        }

        [Test]
        public void should_not_save_when_asked_not_to()
        {
            Subject.Start(_game);
            Subject.Stop("0123456789abcdef", false);

            Mocker.GetMock<IPlayEngine>().Verify(p => p.GetState(It.IsAny<string>()), Times.Never());
            File.Exists(Subject.StatePath(_game)).Should().BeFalse();
        }

        [Test]
        public void should_refuse_an_unknown_session()
        {
            Subject.Start(_game);

            Assert.Throws<PlayEngineException>(() => Subject.Answer("ffffffffffffffff", "v=0"));
            Assert.Throws<PlayEngineException>(() => Subject.Stop("ffffffffffffffff", true));
        }

        [Test]
        public void should_refuse_to_start_what_cannot_stream()
        {
            Mocker.GetMock<IPlayEngine>().SetupGet(p => p.IsAvailable).Returns(false);

            Assert.Throws<PlayEngineException>(() => Subject.Start(_game));
        }
    }

    [TestFixture]
    public class PlayEngineCheckFixture : CoreTest<PlayEngineCheck>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<ILocalizationService>()
                  .Setup(l => l.GetLocalizedString(It.IsAny<string>(), It.IsAny<Dictionary<string, object>>()))
                  .Returns("message");
        }

        [Test]
        public void should_be_quiet_without_stream_only_games()
        {
            Mocker.GetMock<IGameService>().Setup(g => g.GetAll()).Returns(new List<Game> { new Game { PlatformKey = "snes" } });

            Subject.Check().ShouldBeOk();
        }

        [Test]
        public void should_notice_stream_only_games_without_the_streamer()
        {
            Mocker.GetMock<IGameService>().Setup(g => g.GetAll()).Returns(new List<Game> { new Game { PlatformKey = "gc" } });

            Subject.Check().ShouldBeNotice();
        }

        [Test]
        public void should_be_quiet_when_the_streamer_is_there()
        {
            Mocker.GetMock<IPlayEngine>().SetupGet(p => p.IsAvailable).Returns(true);
            Mocker.GetMock<IGameService>().Setup(g => g.GetAll()).Returns(new List<Game> { new Game { PlatformKey = "gc" } });

            Subject.Check().ShouldBeOk();
        }
    }
}
