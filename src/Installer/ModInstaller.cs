using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TournoiDelom.Installer
{
    /// <summary>Ce qui démarre les mods dans le jeu.</summary>
    public enum ModLoader
    {
        None,
        /// <summary>Unity Doorstop, posé par cet installeur.</summary>
        Ours,
        UnityModManager,
        /// <summary>Un autre chargeur (BepInEx…), qu'on ne remplace pas.</summary>
        Other
    }

    /// <summary>Une erreur à montrer telle quelle au joueur.</summary>
    public sealed class InstallException : Exception
    {
        public InstallException(string message) : base(message) { }
    }

    /// <summary>
    /// Installe, met à jour et retire le mod dans un dossier du jeu. Ne touche qu'à ses propres fichiers.
    /// Le mod va toujours dans Mods/TournoiDelom ; le chargeur n'est ajouté que si Unity Mod Manager n'est pas là.
    /// </summary>
    public sealed class ModInstaller
    {
        public const string GameName = "A Dance of Fire and Ice";
        private const string ModName = "TournoiDelom", Proxy = "winhttp.dll", Config = "doorstop_config.ini";
        private const string ModPrefix = "mod/", LoaderPrefix = "loader/";
        /// <summary>Fichiers du joueur : gardés à la mise à jour, et à la désinstallation s'il le souhaite.</summary>
        private static readonly string[] PlayerFiles = { "Settings.xml", "Mappool.json" };

        private readonly IReadOnlyDictionary<string, byte[]> _files;
        private readonly string _game, _mod;

        /// <param name="files">Contenu à installer : « mod/… », « loader/… » et « winhttp.dll ».</param>
        public ModInstaller(string game, IReadOnlyDictionary<string, byte[]> files)
        {
            _game = game;
            _files = files;
            _mod = Path.Combine(game, "Mods", ModName);
        }

        private string ConfigPath => Path.Combine(_game, Config);
        private string ProxyPath => Path.Combine(_game, Proxy);
        private string LoaderFolder => Path.Combine(_mod, "Loader");
        private static string ManagedOf(string game) => Path.Combine(game, GameName + "_Data", "Managed");

        public static bool IsGameFolder(string folder)
        {
            try { return !string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, GameName + ".exe")) && File.Exists(Path.Combine(ManagedOf(folder), "Assembly-CSharp.dll")); }
            catch (ArgumentException) { return false; } // caractères interdits dans le chemin
        }

        // ---- État ----

        /// <summary>Version fournie par cet installeur.</summary>
        public Version Version => VersionOf(Encoding.UTF8.GetString(_files[ModPrefix + "Info.json"]));

        /// <summary>Version installée, ou null.</summary>
        public Version InstalledVersion
        {
            get
            {
                string info = Path.Combine(_mod, "Info.json");
                if (!File.Exists(Path.Combine(_mod, ModName + ".dll"))) return null;
                return (File.Exists(info) ? VersionOf(File.ReadAllText(info)) : null) ?? new Version(0, 0);
            }
        }

        private static Version VersionOf(string info)
        {
            var match = Regex.Match(info, "\"Version\"\\s*:\\s*\"([^\"]+)\"");
            return match.Success && Version.TryParse(match.Groups[1].Value, out var version) ? version : null;
        }

        /// <summary>Tous les fichiers sont là et identiques à ceux de cet installeur.</summary>
        public bool IsIntact => Targets(Loader).All(f => File.Exists(f.Key) && File.ReadAllBytes(f.Key).SequenceEqual(f.Value));

        public ModLoader Loader
        {
            get
            {
                bool managerFiles = File.Exists(Path.Combine(ManagedOf(_game), "UnityModManager", "UnityModManager.dll"));
                if (managerFiles && IsPatchedByManager()) return ModLoader.UnityModManager;
                if (!File.Exists(ProxyPath)) return ModLoader.None;
                string target = DoorstopTarget();
                if (target == null) return File.ReadAllBytes(ProxyPath).SequenceEqual(_files[Proxy]) ? ModLoader.None : ModLoader.Other;
                if (target.IndexOf("UnityModManager", StringComparison.OrdinalIgnoreCase) >= 0) return managerFiles ? ModLoader.UnityModManager : ModLoader.None;
                return target.IndexOf(ModName, StringComparison.OrdinalIgnoreCase) >= 0 ? ModLoader.Ours : ModLoader.Other;
            }
        }

        private string DoorstopTarget()
        {
            if (!File.Exists(ConfigPath)) return null;
            var match = Regex.Match(File.ReadAllText(ConfigPath), @"^[ \t]*target_assembly[ \t]*=[ \t]*([^\r\n]+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value : null;
        }

        /// <summary>L'autre mode d'installation d'Unity Mod Manager : un appel ajouté dans le code du jeu, sans winhttp.dll.</summary>
        private bool IsPatchedByManager()
        {
            byte[] code = File.ReadAllBytes(Path.Combine(ManagedOf(_game), "Assembly-CSharp.dll")), name = Encoding.ASCII.GetBytes("UnityModManager");
            for (int i = Array.IndexOf(code, name[0]); i >= 0 && i <= code.Length - name.Length; i = Array.IndexOf(code, name[0], i + 1))
            {
                int n = 1;
                while (n < name.Length && code[i + n] == name[n]) n++;
                if (n == name.Length) return true;
            }
            return false;
        }

        // ---- Actions ----

        /// <summary>Chemins complets et contenus à écrire pour ce chargeur.</summary>
        private Dictionary<string, byte[]> Targets(ModLoader loader)
        {
            var targets = _files.Where(f => f.Key.StartsWith(ModPrefix)).ToDictionary(f => Path.Combine(_mod, f.Key.Substring(ModPrefix.Length)), f => f.Value);
            if (loader == ModLoader.UnityModManager) return targets;
            foreach (var f in _files.Where(f => f.Key.StartsWith(LoaderPrefix))) targets.Add(Path.Combine(LoaderFolder, f.Key.Substring(LoaderPrefix.Length)), f.Value);
            targets.Add(ProxyPath, _files[Proxy]);
            targets.Add(ConfigPath, Encoding.ASCII.GetBytes(string.Join("\r\n",
                "# Created by the TournoiDelom installer. Starts the mod without a mod manager.",
                "[General]",
                "enabled = true",
                @"target_assembly = Mods\" + ModName + @"\" + ModName + ".dll",
                "redirect_output_log = false", "")));
            return targets;
        }

        /// <summary>Installation, mise à jour ou réparation : c'est la même opération.</summary>
        public void Install()
        {
            var loader = Loader;
            if (loader == ModLoader.Other)
                throw new InstallException("Another mod loader is already in the folder of the game (winhttp.dll). Uninstall it first, so that nothing of yours is overwritten.");
            var targets = Targets(loader);
            Directory.CreateDirectory(_mod);
            if (loader != ModLoader.UnityModManager) Directory.CreateDirectory(LoaderFolder);

            // Tout est écrit à côté avant de remplacer quoi que ce soit : un disque plein ou un refus laisse l'ancienne version entière.
            try
            {
                foreach (var f in targets) File.WriteAllBytes(f.Key + ".new", f.Value);
                foreach (var f in targets.Keys)
                {
                    if (File.Exists(f)) File.Replace(f + ".new", f, null);
                    else File.Move(f + ".new", f);
                }
            }
            finally
            {
                foreach (var f in targets.Keys) File.Delete(f + ".new");
            }
            DeleteCaches();
            if (loader == ModLoader.UnityModManager) DeleteLoaderFolder();
        }

        public void Uninstall(bool keepPlayerFiles)
        {
            if (Loader == ModLoader.Ours)
            {
                File.Delete(ProxyPath); // d'abord : sans lui, plus rien ne démarre
                File.Delete(ConfigPath);
            }
            if (!Directory.Exists(_mod)) return;
            DeleteCaches();
            DeleteLoaderFolder();
            foreach (string f in _files.Keys.Where(f => f.StartsWith(ModPrefix))) File.Delete(Path.Combine(_mod, f.Substring(ModPrefix.Length)));
            File.Delete(Path.Combine(_mod, "error.log"));
            if (!keepPlayerFiles) foreach (string f in PlayerFiles) File.Delete(Path.Combine(_mod, f));
            DeleteIfEmpty(_mod);
            if (Loader != ModLoader.UnityModManager) DeleteIfEmpty(Path.GetDirectoryName(_mod));
        }

        /// <summary>Copies de la dll que fait Unity Mod Manager.</summary>
        private void DeleteCaches()
        {
            foreach (string f in Directory.GetFiles(_mod, ModName + ".dll.*.cache")) File.Delete(f);
        }

        private void DeleteLoaderFolder()
        {
            if (!Directory.Exists(LoaderFolder)) return;
            foreach (string f in _files.Keys.Where(f => f.StartsWith(LoaderPrefix))) File.Delete(Path.Combine(LoaderFolder, f.Substring(LoaderPrefix.Length)));
            DeleteIfEmpty(LoaderFolder);
        }

        private static void DeleteIfEmpty(string folder)
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
    }
}
