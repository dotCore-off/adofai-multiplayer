using System;
using System.Collections.Generic;
using System.Linq;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.Game
{
    /// <summary>
    /// Roulette des maps, côté host : propose des maps au serveur, qui tire la gagnante et lance l'animation chez tout le monde.
    /// L'host met ensuite la map dans la room, car elle peut devoir être téléchargée d'abord.
    /// </summary>
    public sealed class MapRoulette
    {
        private readonly Session _session;
        private readonly MapLibrary _maps;
        private readonly WorkshopBrowser _workshop;

        private List<MapInfo> _proposed;
        private MapInfo _winner;
        private float _applyAt;
        private bool _waitsForScan;

        /// <summary>Un tirage est demandé ou en cours.</summary>
        public bool IsBusy => _waitsForScan || _winner != null;

        public MapRoulette(Session session, MapLibrary maps, WorkshopBrowser workshop)
        {
            _session = session;
            _maps = maps;
            _workshop = workshop;
            session.RouletteStarted += m =>
            {
                if (_proposed == null || !session.IsHost || m.Winner >= _proposed.Count) return;
                _winner = _proposed[m.Winner];
                _proposed = null;
                _applyAt = Time.realtimeSinceStartup + ProtocolInfo.RouletteMs / 1000f;
            };
        }

        /// <summary>Tire parmi les maps installées que les autres joueurs peuvent obtenir.</summary>
        public void SpinInstalled()
        {
            _maps.Refresh();
            _waitsForScan = true;
        }

        public void Spin(IEnumerable<MapInfo> maps)
        {
            var current = _session.Room?.Map;
            var all = maps.ToList();
            // Pas deux fois la même de suite, tant qu'il reste du choix.
            var others = all.Where(m => m.Key != current?.Key).ToList();
            if (others.Count >= 2) all = others;
            if (all.Count < 2)
            {
                _session.Notify("The roulette needs at least two maps.");
                return;
            }
            for (int i = all.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (all[i], all[j]) = (all[j], all[i]);
            }
            _proposed = all.Take(ProtocolInfo.MaxRouletteMaps).ToList();
            _session.Send(new SpinRoulette { Titles = _proposed.ConvertAll(TitleOf) });
        }

        private static string TitleOf(MapInfo map) =>
            string.IsNullOrEmpty(map.Artist) ? MapLibrary.DisplayTitle(map) : map.Artist + " – " + map.Title;

        public void Update()
        {
            if (!IsBusy) return;
            if (!_session.IsHost || _session.Room.Phase != RoomPhase.Lobby)
            {
                _waitsForScan = false;
                _winner = null;
                return;
            }
            if (_waitsForScan && !_maps.IsScanning)
            {
                _waitsForScan = false;
                // Une map hors Workshop ne pourrait pas être téléchargée par les autres.
                var maps = _maps.Maps.Where(m => m.WorkshopId != 0).ToList();
                Spin(maps.Count >= 2 ? maps : _maps.Maps.Where(m => m.Kind == MapKind.Official));
            }
            if (_winner == null || Time.realtimeSinceStartup < _applyAt) return;
            var winner = _winner;
            _winner = null;
            _workshop.PutInRoom(winner);
        }
    }
}
