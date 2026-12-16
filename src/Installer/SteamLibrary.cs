using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace TournoiDelom.Installer
{
    /// <summary>Retrouve le jeu dans les bibliothèques Steam.</summary>
    public static class SteamLibrary
    {
        public const int AppId = 977950;

        /// <summary>Dossier du jeu, ou null.</summary>
        /// <param name="steam">Dossiers où Steam peut être installé.</param>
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
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { } // disque débranché, fichier abîmé : on passe au suivant
            }
            return null;
        }

        private static IEnumerable<string> Libraries(string steam)
        {
            yield return steam;
            string list = Path.Combine(steam, "steamapps", "libraryfolders.vdf"), text;
            try { text = File.Exists(list) ? File.ReadAllText(list) : ""; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { yield break; }
            // Format actuel : "path" "D:\\Jeux" ; ancien format : "1" "D:\\Jeux".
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
