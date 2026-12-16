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
    /// <summary>Fiche d'une map : image, musique et chiffres, lus dans le fichier local puis complétés une fois le niveau chargé.</summary>
    internal sealed class MapDetails
    {
        private string _key, _path;
        private Task<Info> _reading;
        private Info _info = new Info();
        private bool _searchedOnline;
        /// <summary>Note d'un niveau officiel, ou fourchette du Workshop.</summary>
        private MapRating _otherRating;

        internal sealed class Info
        {
            public float Bpm;
            public MapRating Rating;
            public int Tiles;
            public string ImagePath, SongPath;
            /// <summary>Début de l'extrait musical choisi par l'auteur, en secondes.</summary>
            public float PreviewStart;
        }

        public Texture2D Image { get; private set; }
        public float Bpm => _info.Bpm;
        /// <summary>Une fourchette tant que la map n'est pas installée.</summary>
        public MapRating Rating => _info.Rating.IsKnown ? _info.Rating : _otherRating;
        public int Tiles => _info.Tiles;
        /// <summary>Musique de la map, ou null : pas encore lue, absente, ou niveau officiel.</summary>
        public string SongPath => _info.SongPath;
        public float PreviewStart => _info.PreviewStart;
        /// <summary>Durée à vitesse normale, 0 tant que le niveau n'a pas été chargé.</summary>
        public double Seconds { get; private set; }
        /// <summary>Position dans le niveau en cours, à vitesse normale.</summary>
        public double Elapsed => ADOBase.conductor == null ? 0 : Math.Max(0, Math.Min(Seconds, ADOBase.conductor.songposition_minusi));

        /// <param name="path">Fichier de la map, null s'il n'est pas encore trouvé ou pour un niveau officiel.</param>
        /// <param name="searched">La recherche est terminée : sans fichier, la map n'est pas installée.</param>
        /// <param name="levelLoaded">Le niveau affiché par le jeu est celui de cette map.</param>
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
            // Pas encore installée, ou sans image : celle du Workshop.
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
            catch (Exception e) { Main.LogError(e); } // Steam ne répond pas : il n'y aura pas d'image
        }

        private void ReadLevel()
        {
            var floors = ADOBase.lm != null ? ADOBase.lm.listFloors : null;
            if (floors == null || floors.Count < 2 || ADOBase.conductor == null) return;
            Seconds = floors[floors.Count - 1].entryTime;
            _info.Tiles = floors.Count - 1;
            if (_info.Bpm <= 0) _info.Bpm = ADOBase.conductor.bpm;
        }

        /// <summary>Lecture ciblée, comme dans <see cref="MapLibrary"/> : ces fichiers ne sont pas du JSON strict.</summary>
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

        /// <summary>Fichier cité par la map, ou null. Elle vient d'un inconnu : on ne sort pas de son dossier.</summary>
        private static string FileOf(string level, string name)
        {
            if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
            string folder = Path.GetFullPath(Path.GetDirectoryName(level)) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(folder, name));
            return full.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && File.Exists(full) ? full : null;
        }

        /// <summary>L'image de la map elle-même remplace celle du Workshop, jamais l'inverse.</summary>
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
            if (image != null) image.wrapMode = TextureWrapMode.Clamp; // sinon le flou ramène le bord opposé
            Image = image;
        }
    }
}
