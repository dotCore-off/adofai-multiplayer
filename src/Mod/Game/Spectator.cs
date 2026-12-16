using System;
using System.Collections.Generic;
using System.Linq;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.Game
{
    /// <summary>
    /// Vue du spectateur : le niveau tourne chez lui en autoplay, et les planètes rejouent les frappes du joueur observé.
    /// Tout est montré avec un léger retard, le temps que les frappes arrivent par le réseau. Les scores sont
    /// retardés d'autant, pour ne pas annoncer une erreur avant qu'elle soit visible.
    /// </summary>
    public sealed class Spectator
    {
        /// <summary>Retard du niveau du spectateur sur celui des joueurs, sauf pour un client tournoi qui choisit le sien.</summary>
        public const double DefaultDelaySeconds = 1.2;
        /// <summary>Temps moyen entre une frappe et la réception du score qui la contient.</summary>
        private const double TransportSeconds = 0.2;

        /// <summary>Tout ce qui a été reçu d'un joueur, en avance sur ce qui est montré.</summary>
        internal sealed class Feed
        {
            public readonly Dictionary<int, List<HitInfo>> ByFloor = new Dictionary<int, List<HitInfo>>();
            public readonly Queue<(double At, PlayerScore Score)> Pending = new Queue<(double, PlayerScore)>();
            /// <summary>Tuile atteinte par la dernière frappe acceptée.</summary>
            public int LastFloor;
            public PlayStatus Status;
            public bool HasEnded => Status == PlayStatus.Failed || Status == PlayStatus.Forfeit;
        }

        private readonly Session _session;
        private readonly Dictionary<int, Feed> _feeds = new Dictionary<int, Feed>();

        // Appuis refusés déjà montrés sur la tuile courante.
        private int _floor = -1, _shown;
        private int _matchId;

        /// <summary>Scores à afficher, en phase avec le niveau du spectateur.</summary>
        public Dictionary<int, LiveScore> Scores { get; } = new Dictionary<int, LiveScore>();
        public int ObservedId { get; private set; }
        public LiveScore Observed => Scores.TryGetValue(ObservedId, out var live) ? live : null;
        /// <summary>Retard réel : plus grand que prévu si le niveau a fini de charger après le départ.</summary>
        public double Delay { get; set; } = DefaultDelaySeconds;
        /// <summary>Frappe rejouée en ce moment, null si la tuile est passée en autoplay.</summary>
        public HitInfo Current { get; private set; }

        public Spectator(Session session)
        {
            _session = session;
            session.ScoresReceived += OnScores;
        }

        public void Reset(int matchId)
        {
            _matchId = matchId;
            _feeds.Clear();
            Scores.Clear();
            ObservedId = 0;
            Delay = DefaultDelaySeconds;
            Current = null;
            _floor = -1;
        }

        public void Observe(int playerId)
        {
            if (playerId == ObservedId) return;
            ObservedId = playerId;
            Current = null;
            _floor = -1;
        }

        private void OnScores(Scoreboard board)
        {
            if (board.MatchId != _matchId) return; // la partie suivante se charge pendant la fin de ce replay
            double at = Time.realtimeSinceStartupAsDouble;
            foreach (var p in board.Scores)
            {
                if (!_feeds.TryGetValue(p.PlayerId, out var feed)) _feeds[p.PlayerId] = feed = new Feed();
                feed.Pending.Enqueue((at, p));
                feed.Status = p.Status;
                if (p.NewHits == null) continue;
                foreach (var hit in p.NewHits)
                {
                    if (!feed.ByFloor.TryGetValue(hit.F, out var list)) feed.ByFloor[hit.F] = list = new List<HitInfo>();
                    list.Add(hit);
                    if (hit.L) feed.LastFloor = Math.Max(feed.LastFloor, hit.F + 1);
                }
            }
        }

        public void Update()
        {
            double until = Time.realtimeSinceStartupAsDouble - Math.Max(0, Delay - TransportSeconds);
            foreach (var pair in _feeds)
            {
                var pending = pair.Value.Pending;
                // Avant le départ, rien à retarder : l'état de chargement s'affiche tout de suite.
                while (pending.Count > 0 && (pending.Peek().At <= until || pending.Peek().Score.Status <= PlayStatus.Loaded))
                {
                    if (!Scores.TryGetValue(pair.Key, out var live)) Scores[pair.Key] = live = new LiveScore();
                    live.Apply(pending.Dequeue().Score);
                }
            }
            if (ObservedId == 0 && Scores.Count > 0) Observe(Scores.Keys.Min());
        }

        internal Feed FeedOf(int playerId) => _feeds.TryGetValue(playerId, out var feed) ? feed : null;

        // ---- Replay (appelé par les patches) ----

        /// <summary>Remplace la décision de l'autoplay : la planète avance quand celle du joueur observé a avancé.</summary>
        internal bool ShouldHitNow(scrPlanet planet, bool autoplay)
        {
            int floor = planet.currfloor.seqID;
            if (floor != _floor)
            {
                _floor = floor;
                _shown = 0;
            }
            Current = null;
            if (!_feeds.TryGetValue(ObservedId, out var feed) || !feed.ByFloor.TryGetValue(floor, out var hits)) return autoplay;

            var system = planet.planetarySystem;
            double ms = (planet.angle - planet.targetExitAngle) * (system.isCW ? 1 : -1) / RadiansPerMs(system.speed);
            for (; _shown < hits.Count; _shown++)
            {
                var hit = hits[_shown];
                if (hit.Ms > ms) return false;
                if (hit.L)
                {
                    Current = hit;
                    return true;
                }
                ShowRefusedHit(planet, hit);
            }
            // Le joueur a appuyé sans avancer, et la suite n'est pas arrivée : l'autoplay évite de rester bloqué.
            return autoplay;
        }

        private static void ShowRefusedHit(scrPlanet planet, HitInfo hit)
        {
            if (planet.currfloor.hideJudgment) return;
            planet.player.missesOnCurrFloor.Add(planet.MarkMiss());
            ADOBase.playerManager.hitTextManager.ShowHitText(Margin(hit.J), planet.next, 0f, Mathf.RoundToInt(hit.Ms));
        }

        /// <summary>Angle parcouru par la planète en une milliseconde.</summary>
        internal static double RadiansPerMs(double speed) =>
            Math.PI * ADOBase.conductor.bpm * speed * ADOBase.conductor.song.pitch / 60000.0;

        internal static HitMargin Margin(Judgement j)
        {
            switch (j)
            {
                case Judgement.TooEarly: return HitMargin.TooEarly;
                case Judgement.VeryEarly: return HitMargin.VeryEarly;
                case Judgement.EarlyPerfect: return HitMargin.EarlyPerfect;
                case Judgement.PerfectMinus: return HitMargin.PerfectMinus;
                case Judgement.PerfectPlus: return HitMargin.PerfectPlus;
                case Judgement.LatePerfect: return HitMargin.LatePerfect;
                case Judgement.VeryLate: return HitMargin.VeryLate;
                case Judgement.TooLate: return HitMargin.TooLate;
                case Judgement.Miss: return HitMargin.FailMiss;
                case Judgement.Overload: return HitMargin.FailOverload;
                default: return HitMargin.XPerfect;
            }
        }

        /// <summary>Tuile où le joueur éliminé s'est arrêté, ou null.</summary>
        public scrFloor FloorOfElimination(int playerId)
        {
            if (!Scores.TryGetValue(playerId, out var live) || live.Player.Status != PlayStatus.Failed) return null;
            if (!_feeds.TryGetValue(playerId, out var feed) || feed.ByFloor.Count == 0 || ADOBase.lm == null) return null;
            var floors = ADOBase.lm.listFloors;
            return feed.LastFloor < floors.Count ? floors[feed.LastFloor] : null;
        }
    }
}
