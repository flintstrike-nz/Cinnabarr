using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.MediaFiles;

namespace NzbDrone.Core.Doctor
{
    public class FileNode
    {
        public string Name { get; set; }
        public DateTime LastWrite { get; set; }
        public long Size { get; set; }
    }

    public class FolderNode
    {
        public string Name { get; set; }
        public string Path { get; set; }
        public List<FileNode> Files { get; set; } = new List<FileNode>();
        public List<FolderNode> Folders { get; set; } = new List<FolderNode>();
    }

    public class LeftoverFolder
    {
        public string Path { get; set; }
        public List<string> FileNames { get; set; }
        public long Size { get; set; }
    }

    /// <summary>
    /// Which folders inside a series or movie folder are leftovers: nothing in them is a video, they hold only extras
    /// (info files, pictures, subtitles), and nothing in them has changed for a while. Folders a media server keeps on
    /// purpose, anything an import or download may still be writing, and any folder with a file that is not plainly an
    /// extra are never leftovers.
    /// </summary>
    public static class LeftoverFolderRules
    {
        private static readonly HashSet<string> VideoExtensions = new HashSet<string>(
            MediaFileExtensions.Extensions.Concat(MediaFileExtensions.DiskExtensions).Concat(MediaFileExtensions.StreamingExtensions),
            StringComparer.OrdinalIgnoreCase);

        // Files that are only ever extras of a video. Anything else in a folder (an archive, a document, music) means leave it.
        private static readonly HashSet<string> ExtraExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".nfo", ".txt", ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".tbn", ".xml", ".url", ".sfv", ".md5", ".db", ".ini",
            ".srt", ".ass", ".ssa", ".sub", ".idx", ".sup", ".vtt"
        };

        private static readonly HashSet<string> SubtitleExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".srt", ".ass", ".ssa", ".sub", ".idx", ".sup", ".vtt"
        };

        private static readonly HashSet<string> SubtitleFolderNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "sub", "subs", "subtitle", "subtitles"
        };

        // Folders media servers and players make next to a video, which hold pictures or music on purpose.
        private static readonly HashSet<string> KeptFolderNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "extrafanart", "extrathumbs", "metadata", "theme-music", "backdrops", "banners", "posters"
        };

        public static bool IsVideo(string fileName) => VideoExtensions.Contains(System.IO.Path.GetExtension(fileName));

        // Written by an import or download that has not finished: Cinnabarr's hidden pending files, the engine's partial files.
        public static bool IsInFlight(string fileName)
        {
            return fileName.StartsWith(".", StringComparison.Ordinal) ||
                   fileName.EndsWith(".!qB", StringComparison.OrdinalIgnoreCase) ||
                   fileName.EndsWith(".parts", StringComparison.OrdinalIgnoreCase) ||
                   fileName.EndsWith(".pending", StringComparison.OrdinalIgnoreCase) ||
                   fileName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The topmost leftover folders below a series or movie folder (never the folder itself).</summary>
        public static List<LeftoverFolder> Find(FolderNode root, DateTime now, TimeSpan quietFor)
        {
            var found = new List<LeftoverFolder>();

            Walk(root, now, quietFor, found);

            return found;
        }

        private static void Walk(FolderNode parent, DateTime now, TimeSpan quietFor, List<LeftoverFolder> found)
        {
            foreach (var folder in parent.Folders)
            {
                if (IsLeftover(folder, parent, now, quietFor))
                {
                    var files = AllFiles(folder).ToList();

                    found.Add(new LeftoverFolder
                    {
                        Path = folder.Path,
                        FileNames = files.Select(f => f.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList(),
                        Size = files.Sum(f => f.Size)
                    });
                }
                else
                {
                    Walk(folder, now, quietFor, found);
                }
            }
        }

        public static bool IsLeftover(FolderNode folder, FolderNode parent, DateTime now, TimeSpan quietFor)
        {
            if (folder.Name.StartsWith(".", StringComparison.Ordinal) || KeptFolderNames.Contains(folder.Name))
            {
                return false;
            }

            // Next to a video, a folder of subtitles (a Subs folder) belongs to that video. A folder of info files and
            // pictures beside it is a leftover, such as one a release was unpacked into.
            if (parent.Files.Any(f => IsVideo(f.Name)) && (SubtitleFolderNames.Contains(folder.Name) || AllFiles(folder).Any(f => SubtitleExtensions.Contains(System.IO.Path.GetExtension(f.Name)))))
            {
                return false;
            }

            if (AllFolders(folder).Any(f => f.Name.StartsWith(".", StringComparison.Ordinal) || KeptFolderNames.Contains(f.Name)))
            {
                return false;
            }

            return AllFiles(folder).All(f => !IsVideo(f.Name) &&
                                             !IsInFlight(f.Name) &&
                                             ExtraExtensions.Contains(System.IO.Path.GetExtension(f.Name)) &&
                                             now - f.LastWrite >= quietFor);
        }

        private static IEnumerable<FileNode> AllFiles(FolderNode folder)
        {
            return folder.Files.Concat(folder.Folders.SelectMany(AllFiles));
        }

        private static IEnumerable<FolderNode> AllFolders(FolderNode folder)
        {
            return folder.Folders.Concat(folder.Folders.SelectMany(AllFolders));
        }
    }
}
