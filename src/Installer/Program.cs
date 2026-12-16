using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TournoiDelom.Installer
{
    /// <summary>
    /// Sans argument : la fenêtre. En ligne de commande : --install ou --uninstall, avec --game DOSSIER,
    /// --remove-settings (désinstallation complète) et --quiet (aucun message). Code de retour : 0 si tout va bien.
    /// </summary>
    internal static class Program
    {
        private const int Cancelled = 1223; // l'utilisateur a refusé l'élévation

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string update = Release.TakeRequest(AppDomain.CurrentDomain.BaseDirectory); // téléchargé par le jeu ou par un installeur plus ancien
            string game = After(args, "--game") ?? update ?? FindGame();
            bool install = args.Contains("--install"), uninstall = args.Contains("--uninstall");
            if (!install && !uninstall)
            {
                Application.Run(new MainForm(game, installNow: update != null));
                return 0;
            }
            try
            {
                if (!ModInstaller.IsGameFolder(game)) throw new InstallException(ModInstaller.GameName + " was not found. Add --game \"C:\\path\\to\\the game\".");
                Run(game, install, args.Contains("--remove-settings"), mayElevate: !args.Contains("--elevated"));
                return 0;
            }
            catch (Exception e)
            {
                if (!args.Contains("--quiet")) MessageBox.Show(Explain(e), "TournoiDelom", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
        }

        private static string After(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        private static string FindGame()
        {
            string here = AppDomain.CurrentDomain.BaseDirectory;
            if (ModInstaller.IsGameFolder(here)) return here;
            return SteamLibrary.FindGame(new[]
            {
                (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string)?.Replace('/', '\\'),
                Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam")
            });
        }

        /// <summary>Fichiers à installer, embarqués dans l'exécutable (voir Installer.csproj).</summary>
        public static Dictionary<string, byte[]> Files { get; } = ReadFiles();

        private static Dictionary<string, byte[]> ReadFiles()
        {
            var assembly = Assembly.GetExecutingAssembly();
            var files = new Dictionary<string, byte[]>();
            foreach (string name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("mod/") || n.StartsWith("loader/") || n == "winhttp.dll"))
                using (var stream = assembly.GetManifestResourceStream(name))
                using (var copy = new MemoryStream())
                {
                    stream.CopyTo(copy);
                    files[name] = copy.ToArray();
                }
            return files;
        }

        public static bool IsGameRunning => Process.GetProcessesByName(ModInstaller.GameName).Length > 0;

        /// <summary>Fait le travail, en redemandant les droits d'administrateur si le dossier du jeu les exige.</summary>
        public static void Run(string game, bool install, bool removeSettings, bool mayElevate = true)
        {
            if (IsGameRunning) throw new InstallException("The game is running. Close it, then try again.");
            var installer = new ModInstaller(game, Files);
            try
            {
                if (install) installer.Install();
                else installer.Uninstall(!removeSettings);
            }
            catch (UnauthorizedAccessException) when (mayElevate)
            {
                string arguments = (install ? "--install" : "--uninstall") + " --elevated" + (removeSettings ? " --remove-settings" : "") + " --game \"" + game.TrimEnd('\\') + "\"";
                using (var process = Process.Start(new ProcessStartInfo(Application.ExecutablePath, arguments) { Verb = "runas", UseShellExecute = true }))
                {
                    process.WaitForExit();
                    if (process.ExitCode != 0) throw new InstallException("It didn't work. Nothing else was changed.");
                }
            }
        }

        public static string Explain(Exception e)
        {
            if (e is InstallException) return e.Message;
            if (e is Win32Exception w && w.NativeErrorCode == Cancelled) return "Windows needs your permission to change the folder of the game.";
            if (e is UnauthorizedAccessException) return "Windows doesn't allow changes in the folder of the game.\n" + e.Message;
            if (e is IOException) return "A file could not be changed. Close the game and try again.\n" + e.Message;
            return e.Message;
        }
    }
}
