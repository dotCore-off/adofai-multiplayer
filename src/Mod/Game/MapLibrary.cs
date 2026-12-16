using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using GDMiniJSON;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.Game
{
    /// <summary>
    /// Lists the installed maps (for the host) and makes sure that the player has the map of the room, downloading it from the Workshop if needed.
    /// </summary>
    public sealed class MapLibrary
    {
        private const float PollInterval = 0.5f;
        private const float RetryMissingInterval = 4f;
        private const float StalledAfter = 15f;

        private readonly Session _session;
        private Task<List<(MapInfo Map, MapRating Rating, DateTime Added)>> _scan;
        private Dictionary<string, MapRating> _ratings = new Dictionary<string, MapRating>();
        private Dictionary<string, DateTime> _added = new Dictionary<string, DateTime>();
        private static Dictionary<string, MapRating> _officialRatings;

        // Map of the room.
        private MapInfo _tracked;
        private Task<string> _search;
        private bool _searchedWorkshop, _downloadRequested;
        private float _nextPoll, _lastActivity;

        public List<MapInfo> Maps { get; private set; } = new List<MapInfo>();
        public bool IsScanning => _scan != null;

        public MapStatus Status { get; private set; }
        public float Progress { get; private set; }
        /// <summary>.adofai file to load once <see cref="Status"/> is Ready (null for an official level).</summary>
        public string LevelPath { get; private set; }

        public MapLibrary(Session session)
        {
            _session = session;
            session.RoomChanged += () => Track(session.Room?.Map);
        }

        private static string LocalWorldsDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "A Dance of Fire and Ice", "Worlds");

        public void Update()
        {
            if (_scan != null && _scan.IsCompleted)
            {
                if (_scan.Status == TaskStatus.RanToCompletion)
                {
                    Maps = OfficialMaps().Concat(_scan.Result.Select(r => r.Map)).ToList();
                    var known = _scan.Result.GroupBy(r => RatingKey(r.Map)).Select(g => g.First()).ToList();
                    _ratings = known.ToDictionary(r => RatingKey(r.Map), r => r.Rating);
                    _added = known.ToDictionary(r => RatingKey(r.Map), r => r.Added);
                }
                else Main.LogError(_scan.Exception);
                _scan = null;
            }
            UpdateTracked();
        }

        // ---- List for the host ----

        public void Refresh()
        {
            if (_scan != null) return;
            // Steam is called on the main thread; the files are read in the background.
            var dirs = new List<(string Dir, ulong Id)>();
            try { dirs = SteamMaps.InstalledDirectories(); }
            catch (Exception e) { Main.LogError(e); }
            _scan = Task.Run(() =>
            {
                if (Directory.Exists(LocalWorldsDir)) dirs.AddRange(Directory.GetDirectories(LocalWorldsDir).Select(d => (d, 0UL)));
                return dirs.Select(d => (Map: TryRead(d.Dir, d.Id, out var rating), Rating: rating, Added: Directory.GetCreationTimeUtc(d.Dir))).Where(r => r.Map != null)
                    .OrderBy(r => r.Map.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
            });
        }

        // ---- Difficulty ----

        private static string RatingKey(MapInfo map) => map.WorkshopId != 0 ? "w" + map.WorkshopId : map.Id;

        /// <summary>Unknown unless the map is an official level or is installed.</summary>
        public MapRating RatingOf(MapInfo map)
        {
            if (map == null) return default;
            if (map.Kind == MapKind.Official) return OfficialRating(map.Id);
            return _ratings.TryGetValue(RatingKey(map), out var rating) ? rating : default;
        }

        public DateTime AddedAt(MapInfo map) => _added.TryGetValue(RatingKey(map), out var date) ? date : default;

        /// <summary>Exact if the map is installed, otherwise from the Workshop.</summary>
        public MapRating RatingOf(WorkshopMap map) => _ratings.TryGetValue("w" + map.Id, out var rating) && rating.IsKnown ? rating : map.Rating;

        /// <summary>The game holds a rating for most of its levels, but only reads it in its arcade versions.</summary>
        internal static MapRating OfficialRating(string id)
        {
            if (_officialRatings == null)
            {
                _officialRatings = new Dictionary<string, MapRating>();
                try
                {
                    foreach (var world in (Dictionary<string, object>)Json.Deserialize(Resources.Load<TextAsset>("WorldMetadata").text))
                        if (world.Value is Dictionary<string, object> data && data.TryGetValue("difficulty", out object value))
                            _officialRatings[world.Key] = MapRating.Exact(Convert.ToInt32(value, CultureInfo.InvariantCulture));
                }
                catch (Exception e) { Main.LogError(e); } // other version of the game: the levels stay unrated
            }
            return _officialRatings.TryGetValue(id.Split('-')[0], out var rating) ? rating : default;
        }

        /// <summary>Maps of a kind whose title, artist or author contains the text.</summary>
        internal static List<MapInfo> Filter(List<MapInfo> maps, MapKind kind, string text)
        {
            text = text.Trim();
            bool Match(string value) => value != null && value.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0;
            return maps.Where(m => m.Kind == kind && (text.Length == 0 || Match(m.Title) || Match(m.Artist) || Match(m.Author))).ToList();
        }

        private static IEnumerable<MapInfo> OfficialMaps()
        {
            foreach (string world in WorldData.allWorlds)
            {
                string id = world + "-X";
                if (IsOfficialPlayable(id)) yield return new MapInfo { Kind = MapKind.Official, Id = id, Title = OfficialTitle(id) };
            }
        }

        internal static bool IsOfficialPlayable(string id)
        {
            string world = id.Split('-')[0];
            return id.EndsWith("-X") && WorldData.allWorlds.Contains(world) && RDUtils.CheckDLCLevelPlayable(id);
        }

        private static string OfficialTitle(string id) => StripTags(ADOBase.GetLocalizedLevelName(id));

        /// <summary>Folder of a custom map, null if it isn't installed. Main thread only (Steam).</summary>
        internal static string DirectoryOf(MapInfo map)
        {
            if (map.Kind == MapKind.Official) return null;
            if (map.WorkshopId != 0) return SteamMaps.FindDirectory(map.WorkshopId);
            string dir = Path.Combine(LocalWorldsDir, map.Id);
            return Directory.Exists(dir) ? dir : null;
        }

        /// <summary>Title to display, in the language of the player for an official level.</summary>
        public static string DisplayTitle(MapInfo map)
        {
            if (map == null) return "No map";
            return map.Kind == MapKind.Official && IsOfficialPlayable(map.Id) ? OfficialTitle(map.Id) : map.Title;
        }

        /// <summary>"map by X", or empty.</summary>
        public static string Byline(MapInfo map) => string.IsNullOrEmpty(map.Author) ? "" : "map by " + map.Author;

        /// <summary>Artist, then author: one line each so that they aren't cut, without the unknown ones.</summary>
        public static string[] Credits(MapInfo map) => map.Kind == MapKind.Official ? new[] { "Official level" }
            : new[] { map.Artist, Byline(map) }.Where(s => !string.IsNullOrEmpty(s)).ToArray();

        internal static MapInfo TryRead(string dir, ulong workshopId) => TryRead(dir, workshopId, out _);

        private static MapInfo TryRead(string dir, ulong workshopId, out MapRating rating)
        {
            rating = default;
            try
            {
                string file = FindLevelFile(dir);
                if (file == null) return null;
                byte[] bytes = File.ReadAllBytes(file);
                string text = Encoding.UTF8.GetString(bytes);
                int settings = text.IndexOf("\"settings\"", StringComparison.Ordinal);
                if (settings < 0) return null;
                string song = ReadString(text, settings, "song");
                rating = MapRating.Exact(Mathf.RoundToInt(ReadNumber(text, settings, "difficulty")));
                return new MapInfo
                {
                    Kind = MapKind.Custom,
                    Id = Path.GetFileName(dir),
                    Title = song.Length > 0 ? song : Path.GetFileName(dir),
                    Artist = ReadString(text, settings, "artist"),
                    Author = ReadString(text, settings, "author"),
                    WorkshopId = workshopId,
                    Hash = Hash(bytes)
                };
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
        }

        internal static string FindLevelFile(string dir)
        {
            string main = Path.Combine(dir, "main.adofai");
            if (File.Exists(main)) return main;
            if (!Directory.Exists(dir)) return null;
            return Directory.GetFiles(dir, "*.adofai", SearchOption.AllDirectories)
                .Where(f => !Path.GetFileName(f).StartsWith(".") && Path.GetFileNameWithoutExtension(f) != "backup")
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        }

        /// <summary>
        /// Reads a string in the "settings" block. .adofai files aren't strict JSON (extra commas, line breaks), hence a targeted read instead of a
        /// real parser.
        /// </summary>
        internal static string ReadString(string text, int start, string key)
        {
            var match = new Regex("\"" + key + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"").Match(text, start);
            if (!match.Success) return "";
            string raw = Regex.Replace(match.Groups[1].Value, @"\\(u[0-9a-fA-F]{4}|.)", m =>
            {
                string e = m.Groups[1].Value;
                if (e.Length == 5) return ((char)Convert.ToInt32(e.Substring(1), 16)).ToString();
                return e == "n" || e == "r" || e == "t" ? " " : e;
            });
            return StripTags(raw);
        }

        internal static float ReadNumber(string text, int start, string key)
        {
            var match = new Regex("\"" + key + "\"\\s*:\\s*(-?[0-9.]+(?:[eE][-+]?[0-9]+)?)").Match(text, start);
            return match.Success && float.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : 0;
        }

        internal static string StripTags(string text) => Regex.Replace(text ?? "", "<[^>]*>", "").Trim();

        private static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2")));
        }

        // ---- Availability of the map of the room ----

        private void Track(MapInfo map)
        {
            if (map?.Key == _tracked?.Key) return;
            _tracked = map;
            _search = null;
            _downloadRequested = false;
            _nextPoll = 0;
            LevelPath = null;
            Progress = 0;
            Status = MapStatus.Unknown;
            if (map == null) return;
            SetStatus(MapStatus.Checking);
        }

        private void SetStatus(MapStatus status, float progress = 0)
        {
            // Download progress is reported in steps of 5% so as not to flood the room.
            bool changed = status != Status || (int)(progress * 20) != (int)(Progress * 20);
            Status = status;
            Progress = progress;
            if (changed) _session.Send(new ReportMap { MapKey = _tracked.Key, Status = status, Progress = progress });
        }

        private void UpdateTracked()
        {
            if (_tracked == null || Status == MapStatus.Ready) return;

            if (_tracked.Kind == MapKind.Official)
            {
                bool playable = IsOfficialPlayable(_tracked.Id);
                if (Status == MapStatus.Checking) SetStatus(playable ? MapStatus.Ready : MapStatus.Missing);
                return;
            }

            if (_search != null)
            {
                if (!_search.IsCompleted) return;
                string path = _search.Status == TaskStatus.RanToCompletion ? _search.Result : null;
                _search = null;
                OnSearched(path);
                return;
            }

            if (Time.realtimeSinceStartup < _nextPoll) return;
            _nextPoll = Time.realtimeSinceStartup + PollInterval;
            try
            {
                string workshopDir = _tracked.WorkshopId != 0 ? SteamMaps.FindDirectory(_tracked.WorkshopId) : null;
                if (Status == MapStatus.Downloading && workshopDir == null)
                {
                    if (SteamMaps.IsDownloading(_tracked.WorkshopId)) _lastActivity = Time.realtimeSinceStartup;
                    else if (Time.realtimeSinceStartup - _lastActivity > StalledAfter) Download(); // Steam gave up: try again
                    SetStatus(MapStatus.Downloading, SteamMaps.Progress(_tracked.WorkshopId));
                    return;
                }
                _searchedWorkshop = workshopDir != null;
                StartSearch(workshopDir, Path.Combine(LocalWorldsDir, _tracked.Id));
            }
            catch (Exception e)
            {
                Main.LogError(e);
                _nextPoll = Time.realtimeSinceStartup + RetryMissingInterval;
                SetStatus(MapStatus.Missing);
            }
        }

        private void Download()
        {
            _downloadRequested = true;
            _lastActivity = Time.realtimeSinceStartup;
            SteamMaps.Download(_tracked.WorkshopId);
        }

        private void StartSearch(params string[] dirs)
        {
            string hash = _tracked.Hash;
            _search = Task.Run(() => dirs.Where(d => d != null && Directory.Exists(d)).Select(FindLevelFile)
                .FirstOrDefault(f => f != null && Hash(File.ReadAllBytes(f)) == hash));
        }

        private void OnSearched(string path)
        {
            if (path != null)
            {
                LevelPath = path;
                SetStatus(MapStatus.Ready, 1);
            }
            else if (_searchedWorkshop)
            {
                // Steam says the map is up to date, but it differs from the host's: force a check.
                if (!_downloadRequested) Download();
                _nextPoll = Time.realtimeSinceStartup + RetryMissingInterval;
                SetStatus(MapStatus.DifferentVersion);
            }
            else if (_tracked.WorkshopId != 0 && SteamMaps.Available)
            {
                if (!_downloadRequested) Download();
                SetStatus(MapStatus.Downloading);
            }
            else
            {
                _nextPoll = Time.realtimeSinceStartup + RetryMissingInterval;
                SetStatus(MapStatus.Missing);
            }
        }
    }
}
