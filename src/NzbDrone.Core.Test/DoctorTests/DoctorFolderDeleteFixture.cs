using Moq;
using NUnit.Framework;
using NzbDrone.Core.Doctor;
using NzbDrone.Core.Reorganise;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.DoctorTests
{
    [TestFixture]
    public class DoctorFolderDeleteFixture : CoreTest<DoctorService>
    {
        private DoctorFlag _flag;

        [SetUp]
        public void Setup()
        {
            _flag = new DoctorFlag { Id = 5, MediaType = DoctorMediaType.SeriesFolder, ItemId = 2, Path = "/lib/Show/Season 01/Old", State = DoctorFlagState.Flagged };

            Mocker.GetMock<IDoctorFlagRepository>().Setup(r => r.Get(5)).Returns(_flag);
        }

        [Test]
        public void should_delete_the_folder_when_it_is_still_a_leftover()
        {
            Mocker.GetMock<ILeftoverFolderService>().Setup(s => s.IsStillLeftover(DoctorMediaType.SeriesFolder, 2, _flag.Path)).Returns(true);

            Subject.Delete(5);

            Mocker.GetMock<ILeftoverFolderService>().Verify(s => s.Delete(_flag.Path), Times.Once());
            Mocker.GetMock<IDoctorFlagRepository>().Verify(r => r.Delete(_flag), Times.Once());
        }

        [Test]
        public void should_not_delete_a_folder_that_has_changed_since_it_was_flagged()
        {
            // A video arrived, or the folder is gone: the old flag must never be acted on.
            Mocker.GetMock<ILeftoverFolderService>().Setup(s => s.IsStillLeftover(It.IsAny<DoctorMediaType>(), It.IsAny<int>(), It.IsAny<string>())).Returns(false);

            Subject.Delete(5);

            Mocker.GetMock<ILeftoverFolderService>().Verify(s => s.Delete(It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IDoctorFlagRepository>().Verify(r => r.Delete(_flag), Times.Once());
        }

        [Test]
        public void should_delete_a_rejected_file_that_is_still_a_copy_nobody_needs()
        {
            var flag = new DoctorFlag { Id = 6, MediaType = DoctorMediaType.RejectedFile, ItemId = 2, Path = "/tv/Show.S01E02.mkv", State = DoctorFlagState.Flagged };
            Mocker.GetMock<IDoctorFlagRepository>().Setup(r => r.Get(6)).Returns(flag);
            Mocker.GetMock<ILooseMediaService>().Setup(s => s.IsRejectedDuplicate(flag.Path)).Returns(true);

            Subject.Delete(6);

            Mocker.GetMock<ILooseMediaService>().Verify(s => s.DeleteFile(flag.Path), Times.Once());
            Mocker.GetMock<IDoctorFlagRepository>().Verify(r => r.Delete(flag), Times.Once());
        }

        [Test]
        public void should_not_delete_a_rejected_file_that_is_no_longer_a_rejected_copy()
        {
            // The better file was removed since, so this one would now be an upgrade: it must stay.
            var flag = new DoctorFlag { Id = 6, MediaType = DoctorMediaType.RejectedFile, ItemId = 2, Path = "/tv/Show.S01E02.mkv", State = DoctorFlagState.Flagged };
            Mocker.GetMock<IDoctorFlagRepository>().Setup(r => r.Get(6)).Returns(flag);
            Mocker.GetMock<ILooseMediaService>().Setup(s => s.IsRejectedDuplicate(flag.Path)).Returns(false);

            Subject.Delete(6);

            Mocker.GetMock<ILooseMediaService>().Verify(s => s.DeleteFile(It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IDoctorFlagRepository>().Verify(r => r.Delete(flag), Times.Once());
        }
    }
}
