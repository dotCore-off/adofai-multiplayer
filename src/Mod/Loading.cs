using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TournoiDelom
{
    /// <summary>
    /// Démarrage par Unity Mod Manager (voir Info.json). Tout passe par réflexion :
    /// une référence à UnityModManager.dll empêcherait le mod de démarrer là où il n'est pas installé.
    /// </summary>
    public static class UmmEntry
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public static bool Load(object entry)
        {
            object logger = Get(entry, "Logger");
            var log = (Action<string>)Delegate.CreateDelegate(typeof(Action<string>), logger, logger.GetType().GetMethod("Log", new[] { typeof(string) }));
            var logException = (Action<Exception>)Delegate.CreateDelegate(typeof(Action<Exception>), logger, logger.GetType().GetMethod("LogException", new[] { typeof(Exception) }));
            if (!Main.Load((string)Get(entry, "Path"), log, logException)) return false;
            Handle(entry, "OnToggle", nameof(OnToggle));
            Handle(entry, "OnGUI", nameof(OnGUI));
            return true;
        }

        private static object Get(object target, string name) =>
            target.GetType().GetField(name, Members)?.GetValue(target) ?? target.GetType().GetProperty(name, Members).GetValue(target, null);

        private static void Handle(object entry, string name, string method)
        {
            var field = entry.GetType().GetField(name, Members);
            field.SetValue(entry, Delegate.CreateDelegate(field.FieldType, typeof(UmmEntry).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)));
        }

        private static bool OnToggle(object entry, bool enabled)
        {
            Main.SetEnabled(enabled);
            return true;
        }

        private static void OnGUI(object entry) => GUILayout.Label("Press " + Main.Settings.OpenKey + " in the menu of the game, then click Settings.");
    }

    /// <summary>Démarrage sans gestionnaire de mods : Unity Doorstop appelle <see cref="Doorstop.Entrypoint"/> avant même que le jeu soit chargé.</summary>
    internal static class Standalone
    {
        private static string _folder;

        public static void Prepare()
        {
            string path = Environment.GetEnvironmentVariable("DOORSTOP_INVOKE_DLL_PATH");
            if (string.IsNullOrEmpty(path)) path = typeof(Standalone).Assembly.Location;
            _folder = Path.GetDirectoryName(Path.GetFullPath(path));
            AppDomain.CurrentDomain.AssemblyResolve += ResolveHarmony;
            AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
        }

        private static Assembly ResolveHarmony(object sender, ResolveEventArgs args)
        {
            if (new AssemblyName(args.Name).Name != "0Harmony") return null;
            string path = Path.Combine(_folder, "Loader", "0Harmony.dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        }

        private static void OnAssemblyLoad(object sender, AssemblyLoadEventArgs args)
        {
            if (args.LoadedAssembly.GetName().Name != "Assembly-CSharp") return;
            AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;
            try
            {
                Assembly.Load("0Harmony"); // c'est à lui que le jeu reconnaît qu'il est modifié, pour ne pas envoyer ses rapports d'erreur aux développeurs
                WaitForFirstScene();
            }
            catch (Exception e) { Report(e); }
        }

        /// <summary>À part : cette méthode n'est compilée qu'une fois Unity chargé.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WaitForFirstScene() => SceneManager.sceneLoaded += OnSceneLoaded;

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            try
            {
                if (Main.Load(_folder, text => Debug.Log("[TournoiDelom] " + text), Debug.LogException)) Main.SetEnabled(true);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Report(e);
            }
        }

        /// <summary>Trop tôt pour le journal du jeu : l'erreur va dans un fichier à côté du mod.</summary>
        public static void Report(Exception e)
        {
            try { File.WriteAllText(Path.Combine(_folder ?? ".", "error.log"), DateTime.Now.ToString("s") + Environment.NewLine + e); }
            catch (Exception) { }
        }
    }
}

namespace Doorstop
{
    /// <summary>Le nom de la classe et celui de la méthode sont imposés par Unity Doorstop.</summary>
    public static class Entrypoint
    {
        public static void Start()
        {
            try { TournoiDelom.Standalone.Prepare(); }
            catch (Exception e) { TournoiDelom.Standalone.Report(e); }
        }
    }
}
