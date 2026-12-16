using System;
using System.IO;
using System.Text.RegularExpressions;

namespace TournoiDelom.Installer
{
    /// <summary>Latest version published on GitHub. Shared by the installer and the mod, which download it in their own way.</summary>
    public static class Release
    {
        private const string Repository = "dotCore-off/adofai-multiplayer", Request = "update.txt";

        public const string LatestUrl = "https://api.github.com/repos/" + Repository + "/releases/latest";

        /// <summary>Version in the response of <see cref="LatestUrl"/>, or null.</summary>
        public static Version Parse(string json)
        {
            var match = Regex.Match(json ?? "", "\"tag_name\"\\s*:\\s*\"v(\\d+\\.\\d+\\.\\d+)\"");
            return match.Success ? new Version(match.Groups[1].Value) : null;
        }

        public static string InstallerUrl(Version version) =>
            "https://github.com/" + Repository + "/releases/download/v" + version + "/TournoiDelom-Installer.exe";

        public static string Folder => Path.Combine(Path.GetTempPath(), "TournoiDelom");

        /// <summary>
        /// Saves the downloaded installer and returns its path. The game folder to update goes in a file next to it, because Windows Explorer may be
        /// the one to start it, without arguments.
        /// </summary>
        public static string Save(string folder, Version version, byte[] installer, string game)
        {
            Directory.CreateDirectory(folder);
            foreach (string old in Directory.GetFiles(folder, "*.exe"))
            {
                try { File.Delete(old); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // still open
            }
            string path = Path.Combine(folder, "TournoiDelom-Installer-" + version + ".exe");
            File.WriteAllBytes(path, installer);
            File.WriteAllText(Path.Combine(folder, Request), game);
            return path;
        }

        /// <summary>Game folder to update right away, if the installer was downloaded for that. Works only once.</summary>
        public static string TakeRequest(string folder)
        {
            string path = Path.Combine(folder, Request);
            if (!File.Exists(path)) return null;
            string game = File.ReadAllText(path);
            File.Delete(path);
            return game;
        }
    }
}
