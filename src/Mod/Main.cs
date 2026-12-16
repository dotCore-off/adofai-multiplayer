using System;
using System.IO;
using HarmonyLib;
using TournoiDelom.Game;
using TournoiDelom.Net;
using TournoiDelom.UI;
using UnityEngine;

namespace TournoiDelom
{
    /// <summary>Le mod lui-même, quelle que soit la façon dont il est démarré (voir Loading.cs).</summary>
    public static class Main
    {
        private static Action<string> _log;
        private static Action<Exception> _logError;
        private static Harmony _harmony;
        private static GameObject _root;

        public static Settings Settings { get; private set; }
        public static Session Session { get; private set; }
        public static MapLibrary Maps { get; private set; }
        public static MatchRunner Match { get; private set; }
        public static WorkshopBrowser Workshop { get; private set; }
        public static MapRoulette Roulette { get; private set; }
        public static Updates Updates { get; private set; }
        public static Overlay Overlay { get; private set; }

        /// <summary>Dossier du mod, où il peut écrire.</summary>
        public static string Folder { get; private set; }
        public static string Version => typeof(Main).Assembly.GetName().Version.ToString(3);

        private static string SettingsPath => Path.Combine(Folder, "Settings.xml");

        /// <summary>Faux si le mod tourne déjà, démarré d'une autre façon.</summary>
        public static bool Load(string folder, Action<string> log, Action<Exception> logError)
        {
            const string Flag = "TournoiDelom";
            if (AppDomain.CurrentDomain.GetData(Flag) != null)
            {
                log("Already running, started by another loader.");
                return false;
            }
            AppDomain.CurrentDomain.SetData(Flag, Version);
            Folder = folder;
            _log = log;
            _logError = logError;
            Settings = Settings.Load(SettingsPath, logError);
            return true;
        }

        public static void SaveSettings() => Settings.Save(SettingsPath, LogError);
        public static void Log(string text) => _log(text);
        public static void LogError(Exception e) => _logError(e);

        public static void SetEnabled(bool enabled)
        {
            if (enabled == (_root != null)) return;
            if (enabled)
            {
                Session = new Session();
                Maps = new MapLibrary(Session);
                Match = new MatchRunner(Session, Maps);
                Workshop = new WorkshopBrowser(Session, Maps);
                Roulette = new MapRoulette(Session, Maps, Workshop);
                Updates = new Updates(Session);
                Overlay = new Overlay(Session, Maps, Match, Workshop, Roulette);
                _harmony = new Harmony("TournoiDelom");
                _harmony.PatchAll(typeof(Main).Assembly);
                _root = new GameObject("TournoiDelom");
                UnityEngine.Object.DontDestroyOnLoad(_root);
                _root.AddComponent<Driver>();
                Log("Version " + Version + " is ready.");
            }
            else
            {
                Match.Abandon();
                Overlay.Dispose();
                Session.Disconnect();
                _harmony.UnpatchAll(_harmony.Id);
                UnityEngine.Object.Destroy(_root);
                _root = null;
            }
        }

        private sealed class Driver : MonoBehaviour
        {
            private System.Collections.IEnumerator Start()
            {
                var endOfFrame = new WaitForEndOfFrame();
                while (true)
                {
                    yield return endOfFrame;
                    Match.Stage.EndOfFrame();
                    Overlay.EndOfFrame();
                }
            }

            private void Update()
            {
                Session.Update();
                Maps.Update();
                Workshop.Update();
                Roulette.Update();
                Match.Update();
                Overlay.Update();
            }

            private void OnGUI() => Overlay.Draw();

            private void OnApplicationQuit()
            {
                Overlay.SaveMappool();
                Session.Disconnect();
                OutsideSteam.StopCrashHandler();
            }
        }
    }
}
