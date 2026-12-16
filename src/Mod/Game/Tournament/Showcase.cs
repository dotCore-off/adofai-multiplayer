using System;
using System.Threading.Tasks;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.Game.Tournament
{
    /// <summary>
    /// Map shown between two matches with the settings of the room: its details and preview as soon as it is chosen, then the map itself in autoplay
    /// on demand. It is chosen here and not in the room, where it would count as a pick and load for every player.
    /// </summary>
    internal sealed class Showcase
    {
        private const float PollInterval = 0.5f;
        private const float StalledAfter = 15f;

        private readonly Session _session;
        private readonly MatchRunner _match;
        /// <summary>Speed planned for a map, or null to keep that of the room.</summary>
        private readonly Func<MapInfo, float?> _speedOf;

        private string _roomId, _roomMap;
        /// <summary>Launch requested but not possible yet: the file is missing, or the game is changing level.</summary>
        private bool _wanted;
        private string _path, _error;
        /// <summary>We know whether the map is installed or, for an official level, that it can be played.</summary>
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

        /// <summary>Settings of the map: those of the room when it was launched, at the speed planned for it.</summary>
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
        /// <summary>Never during a match, nor when one is about to start.</summary>
        public bool CanShow => Room.Phase == RoomPhase.Lobby && _session.StartsAt == null && (!_match.IsSpectating || _match.IsShowcasing);
        public bool IsActive => _wanted || IsLoaded;
        /// <summary>The level of the game is <see cref="Map"/>, or is becoming it.</summary>
        private bool IsLoaded => !_wanted && _match.IsShowcasing && _match.Stage.Active;
        public bool IsPlaying => IsLoaded && _match.IsReplaying;
        /// <summary>The last tile is reached: the map stays on screen until it is stopped or another is chosen.</summary>
        public bool IsOver => IsPlaying && Details.Seconds > 0 && Details.Elapsed >= Details.Seconds;

        /// <summary>What is going on when nothing plays, or null.</summary>
        public string Status =>
            _downloading ? "Downloading the map…  " + Mathf.FloorToInt(_progress * 100) + "%"
            : IsActive ? IsPlaying ? null : "Loading the map…"
            : _error;

        // ---- Commands ----

        /// <summary>The scene appears: it shows the map of the room if it is new, otherwise the last one shown.</summary>
        /// <param name="first">Map to show if there is no other.</param>
        /// <param name="chosen">Requested map, which goes before all others.</param>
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

        /// <summary>Presents a map without starting it. Stops the one playing, unless it is the same.</summary>
        public void Select(MapInfo map)
        {
            _error = null; // choosing the same map again restarts its search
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

        // ---- Loop ----

        /// <param name="visible">The scene is on screen.</param>
        public void Update(bool visible)
        {
            if (visible)
            {
                // The host just put a map in the room: that's the one to show.
                if (Room.Map != null && Room.Map.Key != _roomMap) Select(Room.Map);
                _roomMap = Room.Map?.Key;
            }
            if (IsActive && (!visible || !CanPlay)) Stop();
            Details.Update(Map, _path, _searched, IsPlaying);
            if (!visible || !CanPlay)
            {
                _downloading = false; // the timeout of a download doesn't run while no one follows it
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
            var settings = Settings; // read before the launch, which would return those of the previous map
            _wanted = false;
            _match.StartShowcase(Map, _path, settings.Clone());
        }

        /// <summary>Done as soon as the map is chosen: its picture and preview are in its folder.</summary>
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
