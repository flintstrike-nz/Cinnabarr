using System;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Doctor;

namespace NzbDrone.Core.Test.DoctorTests
{
    [TestFixture]
    public class LeftoverFolderRulesFixture
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        private static readonly TimeSpan Quiet = TimeSpan.FromHours(48);

        private static FileNode File(string name, int daysOld = 30) => new FileNode { Name = name, LastWrite = Now.AddDays(-daysOld), Size = 1000 };

        private static FolderNode Folder(string name, params object[] children)
        {
            var folder = new FolderNode { Name = name };

            foreach (var child in children)
            {
                if (child is FileNode file)
                {
                    folder.Files.Add(file);
                }
                else if (child is FolderNode sub)
                {
                    folder.Folders.Add(sub);
                }
            }

            return folder;
        }

        private static void SetPaths(FolderNode folder, string path)
        {
            folder.Path = path;

            foreach (var sub in folder.Folders)
            {
                SetPaths(sub, path + "/" + sub.Name);
            }
        }

        private static FolderNode Series(params object[] children)
        {
            var root = Folder("Show", children);

            SetPaths(root, "/lib/Show");

            return root;
        }

        // A season that also has an episode with its video, so the season itself is not a leftover.
        private static FolderNode Season(params object[] children) => Folder("Season 01", children.Concat(new object[] { Folder("Show.S01E09", File("Show.S01E09.mkv")) }).ToArray());

        private static string[] Find(FolderNode root) => LeftoverFolderRules.Find(root, Now, Quiet).Select(f => f.Path.Replace("/lib/Show/", string.Empty)).ToArray();

        [Test]
        public void should_flag_an_old_episode_folder_holding_only_info_and_pictures()
        {
            var root = Series(Season(
                Folder("Show.S01E01", File("Show.S01E01.nfo"), File("Show.S01E01-thumb.jpg"), File("readme.txt")),
                Folder("Show.S01E02", File("Show.S01E02.mkv"), File("Show.S01E02.nfo"))));

            Find(root).Should().Equal("Season 01/Show.S01E01");
        }

        [Test]
        public void should_flag_a_whole_season_folder_when_nothing_in_it_is_a_video()
        {
            var root = Series(Folder("Season 02", Folder("Show.S02E01", File("a.nfo")), File("season02-poster.jpg")), Folder("Season 01", File("Show.S01E01.mkv")));

            Find(root).Should().Equal("Season 02");
        }

        [Test]
        public void should_flag_an_empty_folder()
        {
            Find(Series(Season(Folder("Old")))).Should().Equal("Season 01/Old");
        }

        [Test]
        public void should_report_only_the_topmost_leftover_folder()
        {
            var root = Series(Season(Folder("Old", File("a.nfo"), Folder("Deeper", File("b.jpg")))));

            Find(root).Should().Equal("Season 01/Old");
        }

        [Test]
        public void should_leave_a_folder_changed_in_the_last_two_days()
        {
            Find(Series(Season(Folder("Show.S01E01", File("Show.S01E01.nfo", daysOld: 1))))).Should().BeEmpty();
        }

        [Test]
        public void should_leave_a_folder_with_a_video_anywhere_beneath_it()
        {
            Find(Series(Season(Folder("Show.S01E01", File("a.nfo"), Folder("Sub", File("b.mkv")))))).Should().BeEmpty();
        }

        [Test]
        public void should_leave_a_subs_folder_next_to_a_video()
        {
            var movie = Folder("Movie", File("Movie.mkv"), Folder("Subs", File("English.srt"), File("French.srt")));
            SetPaths(movie, "/lib/Movie");

            LeftoverFolderRules.Find(movie, Now, Quiet).Should().BeEmpty();
        }

        [Test]
        public void should_flag_a_folder_of_info_files_next_to_the_movie_itself()
        {
            var movie = Folder("Movie", File("Movie.mkv"), Folder("Movie.2019.1080p.BluRay", File("movie.nfo"), File("cover.jpg"), File("RARBG.txt")));
            SetPaths(movie, "/lib/Movie");

            LeftoverFolderRules.Find(movie, Now, Quiet).Select(f => f.Path).Should().Equal("/lib/Movie/Movie.2019.1080p.BluRay");
        }

        [Test]
        public void should_leave_a_folder_of_subtitles_with_an_unusual_name_next_to_a_video()
        {
            var movie = Folder("Movie", File("Movie.mkv"), Folder("Languages", File("a.srt"), File("a.nfo")));
            SetPaths(movie, "/lib/Movie");

            LeftoverFolderRules.Find(movie, Now, Quiet).Should().BeEmpty();
        }

        [TestCase("archive.rar")]
        [TestCase("notes.pdf")]
        [TestCase("song.mp3")]
        [TestCase("setup.exe")]
        public void should_leave_a_folder_with_a_file_that_is_not_plainly_an_extra(string name)
        {
            Find(Series(Season(Folder("Old", File("a.nfo"), File(name))))).Should().BeEmpty();
        }

        [TestCase(".actors")]
        [TestCase("extrafanart")]
        [TestCase("metadata")]
        public void should_leave_folders_media_servers_keep(string name)
        {
            Find(Series(Season(Folder(name, File("a.jpg"))))).Should().BeEmpty();
        }

        [TestCase(".Show.S01E01.mkv.ab12cd34.pending")]
        [TestCase("Show.S01E01.mkv.!qB")]
        [TestCase(".0123456789abcdef.parts")]
        public void should_leave_a_folder_an_import_or_download_is_still_writing(string name)
        {
            Find(Series(Season(Folder("Show.S01E01", File("a.nfo"), File(name))))).Should().BeEmpty();
        }

        [Test]
        public void should_never_flag_the_series_folder_itself_or_a_season_with_videos()
        {
            var root = Series(File("poster.jpg"), File("tvshow.nfo"), Folder("Season 01", File("Show.S01E01.mkv")));

            Find(root).Should().BeEmpty();
        }
    }
}
