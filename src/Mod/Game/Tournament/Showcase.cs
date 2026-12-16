using System;
using System.Threading.Tasks;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.Game.Tournament
{
    /// <summary>
    /// Map montrée en autoplay entre deux parties, avec les réglages de la room. Elle est choisie ici et non dans la room :
    /// y mettre une map la compterait comme un pick et la ferait charger à tous les joueurs.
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
        /// <summary>Demandée, mais pas encore lancée.</summary>
        private bool _wanted;
        private string _path, _error;
        private bool _searched, _downloading;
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

        /// <summary>Ce qui se passe quand rien n'est joué, ou null.</summary>
        public string Status =>
            _wanted && _downloading ? "Downloading the map…  " + Mathf.FloorToInt(_progress * 100) + "%"
            : IsActive ? IsPlaying ? null : "Loading the map…"
            : _error;

        // ---- Commandes ----

        /// <summary>La scène vient de s'afficher : elle joue la map de la room si elle est nouvelle, sinon la dernière montrée.</summary>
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
            if (chosen != null) Select(chosen);
            else if (Room.Map != null && Room.Map.Key != _roomMap) Select(Room.Map);
            else if (Map == null) Select(first);
            _roomMap = Room.Map?.Key;
            Play();
        }

        public void Show(MapInfo map)
        {
            Select(map);
            Play();
        }

        public void Play()
        {
            _error = null;
            _wanted = CanPlay;
            _nextPoll = 0;
        }

        public void Stop()
        {
            _wanted = false;
            _match.StopShowcase();
        }

        private void Select(MapInfo map)
        {
            if (map?.Key == Map?.Key) return;
            Map = map;
            _path = _error = null;
            _search = null;
            _searched = _downloading = false;
        }

        private void Fail(string text)
        {
            Stop();
            _error = text;
        }

        // ---- Boucle ----

        /// <param name="visible">La scène est à l'écran.</param>
        public void Update(bool visible)
        {
            if (visible)
            {
                // L'host vient de mettre une map dans la room : c'est elle qu'il faut montrer.
                if (Room.Map != null && Room.Map.Key != _roomMap) Show(Room.Map);
                _roomMap = Room.Map?.Key;
            }
            if (IsActive && (!visible || !CanPlay)) Stop();
            Details.Update(Map, _path, _searched, IsPlaying);
            // Certaines maps ne finissent pas sur un portail : la dernière tuile compte aussi comme la fin.
            if (IsPlaying && Details.Seconds > 0 && Details.Elapsed >= Details.Seconds) _match.OnLevelEnded(PlayStatus.Finished);
            if (!_wanted) return;
            try { Prepare(); }
            catch (Exception e)
            {
                Main.LogError(e);
                Fail("This map could not be opened.");
            }
        }

        private void Prepare()
        {
            if (Map.Kind == MapKind.Official)
            {
                if (!MapLibrary.IsOfficialPlayable(Map.Id))
                {
                    Fail("This level can't be played on this computer.");
                    return;
                }
            }
            else if (_path == null)
            {
                Locate();
                return;
            }
            if (_match.Phase == LocalPhase.Launching || _match.Phase == LocalPhase.Leaving) return;
            var settings = Settings; // lus avant le lancement, qui ferait lire ceux de la map précédente
            _wanted = false;
            _match.StartShowcase(Map, _path, settings.Clone());
        }

        private void Locate()
        {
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
            _match.StopShowcase(); // la précédente ne doit pas continuer pendant le téléchargement
            if (!_downloading)
            {
                _downloading = true;
                _lastActivity = now;
                SteamMaps.Download(Map.WorkshopId);
            }
            else if (SteamMaps.IsDownloading(Map.WorkshopId)) _lastActivity = now;
            else if (now - _lastActivity > StalledAfter)
            {
                _downloading = false;
                Fail("This map could not be downloaded.");
                return;
            }
            _progress = SteamMaps.Progress(Map.WorkshopId);
        }
    }
}
