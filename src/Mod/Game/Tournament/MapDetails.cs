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
    /// <summary>Fiche de la map affichée par la vue tournoi, lue dans le fichier local puis complétée une fois le niveau chargé.</summary>
    internal sealed class MapDetails
    {
        private readonly MapLibrary _maps;
        private string _key, _path;
        private Task<Info> _reading;
        private Info _info = new Info();

        internal sealed class Info
        {
            public float Bpm;
            public int Difficulty, Tiles;
            public string ImagePath;
        }

        public Texture2D Image { get; private set; }
        public float Bpm => _info.Bpm;
        /// <summary>Note de difficulté donnée par l'auteur, sur 10. 0 = inconnue.</summary>
        public int Difficulty => _info.Difficulty;
        public int Tiles => _info.Tiles;
        /// <summary>Durée à vitesse normale, 0 tant que le niveau n'a pas été chargé.</summary>
        public double Seconds { get; private set; }

        public MapDetails(MapLibrary maps) { _maps = maps; }

        public void Update(MapInfo map, bool levelLoaded)
        {
            if (map?.Key != _key)
            {
                _key = map?.Key;
                _path = null;
                _reading = null;
                _info = new Info();
                Seconds = 0;
                SetImage(null);
            }
            if (map == null) return;

            if (_path == null && _maps.Status == MapStatus.Ready && _maps.LevelPath != null)
            {
                string path = _path = _maps.LevelPath;
                _reading = Task.Run(() => Read(path));
            }
            if (_reading != null && _reading.IsCompleted)
            {
                if (_reading.Status == TaskStatus.RanToCompletion) _info = _reading.Result;
                _reading = null;
                if (_info.ImagePath != null) LoadImage(_key, _info.ImagePath);
            }
            if (levelLoaded && Seconds <= 0) ReadLevel();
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
            float Number(string key)
            {
                var m = new Regex("\"" + key + "\"\\s*:\\s*(-?[0-9.]+(?:[eE][-+]?[0-9]+)?)").Match(text, settings);
                return m.Success && float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0;
            }

            var angles = Regex.Match(text, "\"angleData\"\\s*:\\s*\\[([^\\]]*)\\]");
            var info = new Info
            {
                Bpm = Number("bpm"),
                Difficulty = Mathf.Clamp(Mathf.RoundToInt(Number("difficulty")), 0, 10),
                Tiles = angles.Success ? angles.Groups[1].Value.Split(',').Count(a => a.Trim().Length > 0)
                    : Regex.Match(text, "\"pathData\"\\s*:\\s*\"([^\"]*)\"").Groups[1].Length
            };
            foreach (string key in new[] { "previewImage", "bgImage" })
            {
                string file = MapLibrary.ReadString(text, settings, key);
                if (file.Length == 0 || file.IndexOfAny(Path.GetInvalidPathChars()) >= 0) continue;
                // Le fichier vient d'un inconnu : on ne sort pas du dossier de la map.
                string folder = Path.GetFullPath(Path.GetDirectoryName(path)) + Path.DirectorySeparatorChar;
                string full = Path.GetFullPath(Path.Combine(folder, file));
                if (!full.StartsWith(folder, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) continue;
                info.ImagePath = full;
                break;
            }
            return info;
        }

        private void LoadImage(string key, string path)
        {
            var request = UnityWebRequestTexture.GetTexture(new Uri(path).AbsoluteUri, nonReadable: true);
            request.SendWebRequest().completed += _ =>
            {
                if (request.result == UnityWebRequest.Result.Success)
                {
                    var loaded = DownloadHandlerTexture.GetContent(request);
                    if (key == _key) SetImage(loaded);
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
