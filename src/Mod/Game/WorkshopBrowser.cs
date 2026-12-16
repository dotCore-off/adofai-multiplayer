using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.Game
{
    /// <summary>
    /// Recherche de maps sur le Workshop par l'host. Une map choisie est téléchargée chez lui puis devient la map
    /// de la room, ce qui déclenche son téléchargement chez les joueurs qui ne l'ont pas (voir <see cref="MapLibrary"/>).
    /// </summary>
    public sealed class WorkshopBrowser
    {
        private const float PollInterval = 0.3f;
        private const float StalledAfter = 15f;

        private readonly Session _session;
        private readonly MapLibrary _library;

        private int _searchId, _page;
        private bool _loading;
        private Task<MapInfo> _read;
        private float _nextPoll, _lastActivity;

        public List<WorkshopMap> Maps { get; } = new List<WorkshopMap>();
        /// <summary>Change à chaque modification de la liste.</summary>
        public int Version { get; private set; }
        public bool HasSearched { get; private set; }
        public bool IsLoading => _loading;
        public bool HasMore { get; private set; }
        public string Error { get; private set; }

        /// <summary>Map en cours de téléchargement pour la room, ou null.</summary>
        public WorkshopMap Pending { get; private set; }
        public float PendingProgress { get; private set; }

        /// <summary>La map téléchargée vient d'être proposée au serveur.</summary>
        public event Action Selected;

        public WorkshopBrowser(Session session, MapLibrary library)
        {
            _session = session;
            _library = library;
        }

        public bool Available => SteamMaps.Available;

        public static bool IsInstalled(WorkshopMap map) => SteamMaps.FindDirectory(map.Id) != null;

        // ---- Recherche ----

        public void Search(string text, WorkshopSort sort, int level)
        {
            _searchId++;
            _page = 0;
            _loading = false;
            HasSearched = true;
            Maps.Clear();
            Version++;
            LoadMore(text, sort, level);
        }

        public async void LoadMore(string text, WorkshopSort sort, int level)
        {
            if (_loading) return;
            int search = _searchId;
            _loading = true;
            HasMore = false;
            Error = null;
            try
            {
                if (!Available) throw new InvalidOperationException("Steam is unavailable: start the game from Steam.");
                text = (text ?? "").Trim();
                var (maps, total) = TryParseId(text, out ulong id)
                    ? await SteamMaps.Find(id)
                    : await SteamMaps.Search(text, sort, level, _page + 1);
                if (search != _searchId) return; // une autre recherche a été lancée entre-temps
                _page++;
                bool any = maps.Count > 0;
                Maps.AddRange(maps.Where(m => !Maps.Exists(known => known.Id == m.Id)));
                Version++;
                HasMore = any && Maps.Count < total;
            }
            catch (Exception e)
            {
                if (search != _searchId) return;
                Error = e.Message;
                Main.LogError(e);
            }
            finally
            {
                if (search == _searchId) _loading = false;
            }
        }

        /// <summary>Accepte un lien du Workshop ou un identifiant seul.</summary>
        internal static bool TryParseId(string text, out ulong id)
        {
            var match = Regex.Match(text, @"^\d{8,}$|steamcommunity\.com/.*[?&]id=(\d+)");
            id = 0;
            return match.Success && ulong.TryParse(match.Groups[1].Success ? match.Groups[1].Value : match.Value, out id);
        }

        // ---- Téléchargement puis sélection ----

        public void Choose(WorkshopMap map)
        {
            Pending = map;
            PendingProgress = 0;
            _read = null;
            _nextPoll = 0;
            _lastActivity = Time.realtimeSinceStartup;
            Error = null;
            if (!IsInstalled(map)) SteamMaps.Download(map.Id);
        }

        public void Cancel() => Pending = null;

        /// <summary>Met dans la room une map déjà connue, après l'avoir téléchargée s'il le faut.</summary>
        public void PutInRoom(MapInfo map)
        {
            if (_session.Room?.Phase != RoomPhase.Lobby) return;
            if (map.Kind == MapKind.Official || _session.IsDemo) _session.Send(new SetMap { Map = map }); // rien à télécharger dans un aperçu
            else if (map.WorkshopId != 0) Choose(new WorkshopMap { Id = map.WorkshopId, Title = map.Title });
            else
            {
                // Relue sur le disque : le fichier a pu changer depuis qu'elle a été listée.
                string dir = MapLibrary.DirectoryOf(map);
                var read = dir == null ? null : MapLibrary.TryRead(dir, 0);
                if (read != null) _session.Send(new SetMap { Map = read });
                else _session.Notify("\"" + map.Title + "\" is not installed on this computer.");
            }
        }

        public void Update()
        {
            if (Pending == null) return;
            if (!_session.IsHost)
            {
                Pending = null;
                return;
            }
            if (_read != null)
            {
                if (!_read.IsCompleted) return;
                var map = _read.Status == TaskStatus.RanToCompletion ? _read.Result : null;
                _read = null;
                var chosen = Pending;
                Pending = null;
                if (map == null)
                {
                    Error = "\"" + chosen.Title + "\" does not contain a playable level.";
                    return;
                }
                _library.Refresh();
                _session.Send(new SetMap { Map = map });
                Selected?.Invoke();
                return;
            }

            float now = Time.realtimeSinceStartup;
            if (now < _nextPoll) return;
            _nextPoll = now + PollInterval;
            string dir = SteamMaps.FindDirectory(Pending.Id);
            if (dir != null)
            {
                ulong id = Pending.Id;
                _read = Task.Run(() => MapLibrary.TryRead(dir, id));
                return;
            }
            PendingProgress = SteamMaps.Progress(Pending.Id);
            if (SteamMaps.IsDownloading(Pending.Id)) _lastActivity = now;
            else if (now - _lastActivity > StalledAfter)
            {
                Error = "Steam could not download \"" + Pending.Title + "\".";
                Pending = null;
            }
        }
    }
}
