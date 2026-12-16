using System;
using System.IO;
using System.Text.RegularExpressions;

namespace TournoiDelom.Installer
{
    /// <summary>La dernière version publiée sur GitHub. Code partagé par l'installeur et par le mod, qui téléchargent chacun à leur façon.</summary>
    public static class Release
    {
        private const string Repository = "dotCore-off/adofai-multiplayer", Request = "update.txt";

        public const string LatestUrl = "https://api.github.com/repos/" + Repository + "/releases/latest";

        /// <summary>Version annoncée par la réponse de <see cref="LatestUrl"/>, ou null.</summary>
        public static Version Parse(string json)
        {
            var match = Regex.Match(json ?? "", "\"tag_name\"\\s*:\\s*\"v(\\d+\\.\\d+\\.\\d+)\"");
            return match.Success ? new Version(match.Groups[1].Value) : null;
        }

        public static string InstallerUrl(Version version) =>
            "https://github.com/" + Repository + "/releases/download/v" + version + "/TournoiDelom-Installer.exe";

        public static string Folder => Path.Combine(Path.GetTempPath(), "TournoiDelom");

        /// <summary>
        /// Range l'installeur téléchargé, avec le dossier du jeu à mettre à jour dans un fichier à côté :
        /// il est parfois lancé par l'explorateur Windows, qui ne transmet pas d'arguments. Renvoie son chemin.
        /// </summary>
        public static string Save(string folder, Version version, byte[] installer, string game)
        {
            Directory.CreateDirectory(folder);
            foreach (string old in Directory.GetFiles(folder, "*.exe"))
            {
                try { File.Delete(old); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // encore ouvert
            }
            string path = Path.Combine(folder, "TournoiDelom-Installer-" + version + ".exe");
            File.WriteAllBytes(path, installer);
            File.WriteAllText(Path.Combine(folder, Request), game);
            return path;
        }

        /// <summary>Dossier du jeu à mettre à jour tout de suite, si l'installeur vient d'être téléchargé pour ça. Ne sert qu'une fois.</summary>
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
