using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace TournoiDelom.Installer
{
    /// <summary>Finds the game in the Steam libraries.</summary>
    public static class SteamLibrary
    {
        public const int AppId = 977950;

        /// <summary>Game folder, or null.</summary>
        /// <param name="steam">Folders where Steam may be installed.</param>
        public static string FindGame(IEnumerable<string> steam)
        {
            foreach (string library in steam.Where(s => !string.IsNullOrEmpty(s)).SelectMany(Libraries).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    string apps = Path.Combine(library, "steamapps"), manifest = Path.Combine(apps, "appmanifest_" + AppId + ".acf");
                    string name = File.Exists(manifest) ? Value(File.ReadAllText(manifest), "installdir") : null;
                    string game = Path.Combine(apps, "common", name ?? ModInstaller.GameName);
                    if (ModInstaller.IsGameFolder(game)) return Path.GetFullPath(game);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { } // unplugged drive or damaged file: try the next one
            }
            return null;
        }

        private static IEnumerable<string> Libraries(string steam)
        {
            yield return steam;
            string list = Path.Combine(steam, "steamapps", "libraryfolders.vdf"), text;
            try { text = File.Exists(list) ? File.ReadAllText(list) : ""; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { yield break; }
            // Current format: "path" "D:\\Games"; old format: "1" "D:\\Games".
            foreach (Match m in Regex.Matches(text, "\"(?:path|\\d+)\"\\s+\"((?:[^\"\\\\]|\\\\.)*[:/\\\\](?:[^\"\\\\]|\\\\.)*)\"")) yield return Unescape(m.Groups[1].Value);
        }

        private static string Value(string vdf, string key)
        {
            var match = Regex.Match(vdf, "\"" + key + "\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);
            return match.Success ? Unescape(match.Groups[1].Value) : null;
        }

        private static string Unescape(string value) => Regex.Replace(value, @"\\(.)", "$1");
    }
}
