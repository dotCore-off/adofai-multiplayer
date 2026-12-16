using System;
using System.Threading.Tasks;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.Game.Tournament
{
    /// <summary>
    /// Map montrée entre deux parties, avec les réglages de la room : sa fiche et son extrait dès qu'elle est choisie, puis la map
    /// elle-même en autoplay quand on le demande. Elle est choisie ici et non dans la room : y mettre une map la compterait comme
    /// un pick et la ferait charger à tous les joueurs.
    /// </summary>
    internal sealed class Showcase
    {
        private const float PollInterval = 0.5f;
        private const float StalledAfter = 15f;

        private readonly Session _session;
        private readonly MatchRunner _match;
        /// <summary>Vitesse prévue pour une map, ou null pour garder celle de la room.</summary>
        private readonly Func<MapInfo, float?> _speedOf;

        private string _roomId, _roomMap;
        /// <summary>Lancement demandé, mais pas encore possible : le fichier manque, ou le jeu change de niveau.</summary>
        private bool _wanted;
        private string _path, _error;
        /// <summary>On sait si la map est installée. Pour un niveau officiel : il est jouable.</summary>
        private bool _searched;
        private bool _downloading;
        private Task<string> _search;
        private float _nextPoll, _lastActivity, _progress;

        public MapInfo Map { get; private set; }
        public MapDetails Details { get; } = new MapDetails();

        public Showcase(Session session, MatchRunner match, Func<MapInfo, float?> speedOf)
        {
            _speedOf = speedOf;
            _session = session;
            _match = match;
        }

        private RoomInfo Room => _session.Room;

        /// <summary>Réglages de la map affichée : ceux de la room au moment où elle a été lancée, à la vitesse prévue pour elle.</summary>
        public RoomSettings Settings
        {
            get
            {
                if (IsLoaded) return _match.Settings;
                if (Map == null || !(_speedOf(Map) is float speed)) return Room.Settings;
                var settings = Room.Settings.Clone();
                settings.Speed = speed;
                return settings;
            }
        }
        public bool CanPlay => Map != null && CanShow;
        /// <summary>Jamais pendant une partie, ni quand elle est sur le point de commencer.</summary>
        public bool CanShow => Room.Phase == RoomPhase.Lobby && _session.StartsAt == null && (!_match.IsSpectating || _match.IsShowcasing);
        public bool IsActive => _wanted || IsLoaded;
        /// <summary>Le niveau du jeu est celui de <see cref="Map"/>, ou le devient.</summary>
        private bool IsLoaded => !_wanted && _match.IsShowcasing && _match.Stage.Active;
        public bool IsPlaying => IsLoaded && _match.IsReplaying;
        /// <summary>La dernière tuile est atteinte : la map reste à l'écran jusqu'à ce qu'on l'arrête ou qu'on en choisisse une autre.</summary>
        public bool IsOver => IsPlaying && Details.Seconds > 0 && Details.Elapsed >= Details.Seconds;

        /// <summary>Ce qui se passe quand rien n'est joué, ou null.</summary>
        public string Status =>
            _downloading ? "Downloading the map…  " + Mathf.FloorToInt(_progress * 100) + "%"
            : IsActive ? IsPlaying ? null : "Loading the map…"
            : _error;

        // ---- Commandes ----

        /// <summary>La scène vient de s'afficher : elle présente la map de la room si elle est nouvelle, sinon la dernière montrée.</summary>
        /// <param name="first">Map à montrer s'il n'y en a aucune autre.</param>
        /// <param name="chosen">Map demandée, qui passe avant toutes les autres.</param>
        public void Open(MapInfo first, MapInfo chosen)
        {
            if (Room.Id != _roomId)
            {
                _roomId = Room.Id;
                _roomMap = null;
                Select(null);
            }
            Select(chosen ?? (Room.Map != null && Room.Map.Key != _roomMap ? Room.Map : Map ?? first));
            _roomMap = Room.Map?.Key;
        }

        /// <summary>Présente une map sans la lancer. Celle qui joue s'arrête, sauf si c'est la même.</summary>
        public void Select(MapInfo map)
        {
            _error = null; // choisir de nouveau la même map relance sa recherche
            _nextPoll = 0;
            if (map?.Key == Map?.Key) return;
            Stop();
            Map = map;
            _path = null;
            _search = null;
            _searched = _downloading = false;
        }

        public void Play()
        {
            _error = null;
            _nextPoll = 0;
            _wanted = CanPlay;
        }

        public void Stop()
        {
            _wanted = false;
            _match.StopShowcase();
        }

        private void Fail(string text)
        {
            Stop();
            _downloading = false;
            _error = text;
        }

        // ---- Boucle ----

        /// <param name="visible">La scène est à l'écran.</param>
        public void Update(bool visible)
        {
            if (visible)
            {
                // L'host vient de mettre une map dans la room : c'est elle qu'il faut montrer.
                if (Room.Map != null && Room.Map.Key != _roomMap) Select(Room.Map);
                _roomMap = Room.Map?.Key;
            }
            if (IsActive && (!visible || !CanPlay)) Stop();
            Details.Update(Map, _path, _searched, IsPlaying);
            if (!visible || !CanPlay)
            {
                _downloading = false; // le délai d'un téléchargement ne court pas pendant qu'on ne le suit plus
                return;
            }
            if (_error != null) return;
            try
            {
                if (!IsFound) Locate();
                else if (_wanted) Launch();
            }
            catch (Exception e)
            {
                Main.LogError(e);
                Fail("This map could not be opened.");
            }
        }

        private bool IsFound => Map.Kind == MapKind.Official ? _searched : _path != null;

        private void Launch()
        {
            if (_match.Phase == LocalPhase.Launching || _match.Phase == LocalPhase.Leaving) return;
            var settings = Settings; // lus avant le lancement, qui ferait lire ceux de la map précédente
            _wanted = false;
            _match.StartShowcase(Map, _path, settings.Clone());
        }

        /// <summary>Dès que la map est choisie, sans attendre son lancement : son image et son extrait sont dans son dossier.</summary>
        private void Locate()
        {
            if (Map.Kind == MapKind.Official)
            {
                _searched = MapLibrary.IsOfficialPlayable(Map.Id);
                if (!_searched) Fail("This level can't be played on this computer.");
                return;
            }
            if (_search != null)
            {
                if (!_search.IsCompleted) return;
                _path = _search.Status == TaskStatus.RanToCompletion ? _search.Result : null;
                _search = null;
                _searched = true;
                if (_path == null) Fail("This map could not be read.");
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (now < _nextPoll) return;
            _nextPoll = now + PollInterval;
            string dir = MapLibrary.DirectoryOf(Map);
            if (dir != null)
            {
                _downloading = false;
                _search = Task.Run(() => MapLibrary.FindLevelFile(dir));
                return;
            }
            _searched = true;
            if (Map.WorkshopId == 0 || !SteamMaps.Available)
            {
                Fail("This map is not installed on this computer.");
                return;
            }
            if (!_downloading)
            {
                _downloading = true;
                _lastActivity = now;
                SteamMaps.Download(Map.WorkshopId);
            }
            else if (SteamMaps.IsDownloading(Map.WorkshopId)) _lastActivity = now;
            else if (now - _lastActivity > StalledAfter)
            {
                Fail("This map could not be downloaded.");
                return;
            }
            _progress = SteamMaps.Progress(Map.WorkshopId);
        }
    }
}
