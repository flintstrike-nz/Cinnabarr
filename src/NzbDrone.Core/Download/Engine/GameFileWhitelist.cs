using System;
using System.Collections.Generic;
using System.IO;
using NzbDrone.Core.Games;

namespace NzbDrone.Core.Download.Engine
{
    // The files a game torrent may download (docs/cinnabarr/GAMES.md section 2): ROM and disc image files the Games
    // library plays, and the track and sub-channel files a .cue or .ccd disc image points at. Programs, readmes and
    // everything else stay excluded. Only the real final extension counts, so "game.iso.exe" is not a game.
    public static class GameFileWhitelist
    {
        private static readonly HashSet<string> DiscTrackExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".bin", ".ccd", ".sub", ".sbi"
        };

        public static bool IsWanted(string fileName)
        {
            var extension = fileName == null ? string.Empty : Path.GetExtension(fileName.Replace('\\', '/'));

            return extension.Length > 1 && (GamePlatforms.IsRomExtension(extension) || DiscTrackExtensions.Contains(extension));
        }
    }
}
