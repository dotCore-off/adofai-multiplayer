using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TournoiDelom.Protocol;
using UnityEngine;
using UnityEngine.Networking;

namespace TournoiDelom.Game.Tournament
{
    /// <summary>Picture, song and figures of a map, read from the local file then completed once the level is loaded.</summary>
    internal sealed class MapDetails
    {
        private string _key, _path;
        private Task<Info> _reading;
        private Info _info = new Info();
        private bool _searchedOnline;
        /// <summary>Rating of an official level, or range from the Workshop.</summary>
        private MapRating _otherRating;

        internal sealed class Info
        {
            public float Bpm;
            public MapRating Rating;
            public int Tiles;
            public string ImagePath, SongPath;
            /// <summary>Start of the preview chosen by the author, in seconds.</summary>
            public float PreviewStart;
        }

        public Texture2D Image { get; private set; }
        public float Bpm => _info.Bpm;
        /// <summary>A range until the map is installed.</summary>
        public MapRating Rating => _info.Rating.IsKnown ? _info.Rating : _otherRating;
        public int Tiles => _info.Tiles;
        /// <summary>Song of the map, or null: not read yet, missing, or official level.</summary>
        public string SongPath => _info.SongPath;
        public float PreviewStart => _info.PreviewStart;
        /// <summary>Length at normal speed, 0 until the level has been loaded.</summary>
        public double Seconds { get; private set; }
        /// <summary>Position in the current level, at normal speed.</summary>
        public double Elapsed => ADOBase.conductor == null ? 0 : Math.Max(0, Math.Min(Seconds, ADOBase.conductor.songposition_minusi));

        /// <param name="path">File of the map, null if not found yet or for an official level.</param>
        /// <param name="searched">The search is over: without a file, the map isn't installed.</param>
        /// <param name="levelLoaded">The level shown by the game is this map.</param>
        public void Update(MapInfo map, string path, bool searched, bool levelLoaded)
        {
            if (map?.Key != _key)
            {
                _key = map?.Key;
                _path = null;
                _reading = null;
                _info = new Info();
                Seconds = 0;
                _searchedOnline = false;
                _otherRating = map?.Kind == MapKind.Official ? MapLibrary.OfficialRating(map.Id) : default;
                SetImage(null);
            }
            if (map == null) return;

            if (_path == null && path != null)
            {
                _path = path;
                _reading = Task.Run(() => Read(path));
            }
            if (_reading != null && _reading.IsCompleted)
            {
                if (_reading.Status == TaskStatus.RanToCompletion) _info = _reading.Result;
                _reading = null;
                if (_info.ImagePath != null) LoadImage(_key, new Uri(_info.ImagePath).AbsoluteUri);
            }
            // Not installed yet, or without a picture: use that of the Workshop.
            bool hasNone = _path != null ? _reading == null && _info.ImagePath == null : searched;
            if (hasNone && !_searchedOnline && Image == null && map.WorkshopId != 0 && SteamMaps.Available) FindOnline(_key, map.WorkshopId);
            if (levelLoaded && Seconds <= 0) ReadLevel();
        }

        private async void FindOnline(string key, ulong id)
        {
            _searchedOnline = true;
            try
            {
                var (maps, _) = await SteamMaps.Find(id);
                if (maps.Count == 0 || key != _key) return;
                _otherRating = maps[0].Rating;
                string url = maps[0].PreviewUrl;
                if (string.IsNullOrEmpty(url) || Image != null) return;
                LoadImage(key, url.Contains("?") ? url : url + "?imw=1280&imh=720&ima=fit");
            }
            catch (Exception e) { Main.LogError(e); } // Steam doesn't answer: there will be no picture
        }

        private void ReadLevel()
        {
            var floors = ADOBase.lm != null ? ADOBase.lm.listFloors : null;
            if (floors == null || floors.Count < 2 || ADOBase.conductor == null) return;
            Seconds = floors[floors.Count - 1].entryTime;
            _info.Tiles = floors.Count - 1;
            if (_info.Bpm <= 0) _info.Bpm = ADOBase.conductor.bpm;
        }

        /// <summary>Targeted read, as in <see cref="MapLibrary"/>: these files aren't strict JSON.</summary>
        internal static Info Read(string path)
        {
            string text = File.ReadAllText(path);
            int settings = Math.Max(0, text.IndexOf("\"settings\"", StringComparison.Ordinal));
            float Number(string key) => MapLibrary.ReadNumber(text, settings, key);

            var angles = Regex.Match(text, "\"angleData\"\\s*:\\s*\\[([^\\]]*)\\]");
            var info = new Info
            {
                Bpm = Number("bpm"),
                Rating = MapRating.Exact(Mathf.RoundToInt(Number("difficulty"))),
                Tiles = angles.Success ? angles.Groups[1].Value.Split(',').Count(a => a.Trim().Length > 0)
                    : Regex.Match(text, "\"pathData\"\\s*:\\s*\"([^\"]*)\"").Groups[1].Length
            };
            info.ImagePath = FileOf(path, MapLibrary.ReadString(text, settings, "previewImage")) ?? FileOf(path, MapLibrary.ReadString(text, settings, "bgImage"));
            info.SongPath = FileOf(path, MapLibrary.ReadString(text, settings, "songFilename"));
            info.PreviewStart = Number("previewSongStart");
            return info;
        }

        /// <summary>File named by the map, or null. It comes from a stranger: never leave its folder.</summary>
        private static string FileOf(string level, string name)
        {
            if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
            string folder = Path.GetFullPath(Path.GetDirectoryName(level)) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(folder, name));
            return full.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && File.Exists(full) ? full : null;
        }

        /// <summary>The map's own picture replaces that of the Workshop, never the other way round.</summary>
        private void LoadImage(string key, string url)
        {
            bool online = url.StartsWith("http", StringComparison.OrdinalIgnoreCase);
            var request = UnityWebRequestTexture.GetTexture(url, nonReadable: true);
            request.timeout = 20;
            request.SendWebRequest().completed += _ =>
            {
                if (request.result == UnityWebRequest.Result.Success)
                {
                    var loaded = DownloadHandlerTexture.GetContent(request);
                    if (key == _key && !(online && Image != null)) SetImage(loaded);
                    else UnityEngine.Object.Destroy(loaded);
                }
                request.Dispose();
            };
        }

        private void SetImage(Texture2D image)
        {
            if (Image != null) UnityEngine.Object.Destroy(Image);
            if (image != null) image.wrapMode = TextureWrapMode.Clamp; // otherwise the blur brings in the opposite edge
            Image = image;
        }
    }
}
