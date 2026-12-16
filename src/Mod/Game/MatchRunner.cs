using System;
using System.Collections.Generic;
using System.Linq;
using TournoiDelom.Game.Tournament;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TournoiDelom.Game
{
    public enum LocalPhase
    {
        /// <summary>Pas de partie, ou partie suivie seulement par le tableau des scores.</summary>
        None,
        /// <summary>Le niveau se charge.</summary>
        Launching,
        /// <summary>Le niveau est chargé, on attend le départ commun.</summary>
        Waiting,
        Playing,
        /// <summary>Terminé, éliminé ou forfait : on attend la fin des autres puis le retour au menu.</summary>
        Done,
        /// <summary>Retour au menu en cours : le niveau reste verrouillé jusqu'au changement de scène.</summary>
        Leaving
    }

    /// <summary>Partie vue du joueur local : lancement, départ synchronisé, mesure des frappes et envoi du score, ou replay pour un spectateur.</summary>
    public sealed class MatchRunner
    {
        private const float SendInterval = 0.1f;
        private const float RelaunchDelay = 8f;
        private const double MaxOutroSeconds = 4;
        /// <summary>Une musique absente ou illisible ne doit pas bloquer le départ.</summary>
        private const double MaxSongSeconds = 15;
        /// <summary>Temps laissé à la fin d'une map montrée avant de revenir au menu.</summary>
        private const double ShowcaseOutroSeconds = 3;
        /// <summary>Bornes du retard de la vue tournoi, en secondes. Le serveur attend les spectateurs plus longtemps que le maximum.</summary>
        public const int MinTournamentDelay = 2, MaxTournamentDelay = 10;

        private readonly Session _session;
        private readonly MapLibrary _maps;

        private MatchLoad _match, _next;
        private float _launchedAt, _nextSend;
        private bool _sceneLoaded;
        private double? _goAt, _leaveAt, _reportAt;
        private double _delay;
        private bool _spectating, _showcase;
        private string _levelPath;
        private PlayStatus? _pendingEnd;

        private List<HitInfo> _hits = new List<HitInfo>();
        private int[] _counts = new int[JudgementRules.Count];
        private int _combo, _maxCombo, _hitCount;

        public LocalPhase Phase { get; private set; }
        public RoomSettings Settings => _match?.Settings;
        /// <summary>Le niveau affiché appartient à une partie multijoueur : le jeu ne doit ni pauser, ni relancer, ni sauvegarder.</summary>
        public bool OwnsLevel => Phase != LocalPhase.None;
        public bool IsPlayingOrLoading => Phase == LocalPhase.Launching || Phase == LocalPhase.Waiting || Phase == LocalPhase.Playing;
        /// <summary>Le niveau affiché est celui d'un spectateur : il rejoue les frappes d'un joueur et n'envoie rien.</summary>
        public bool IsSpectating => _spectating && IsPlayingOrLoading;
        /// <summary>Le replay est en cours (et non le chargement).</summary>
        public bool IsReplaying => _spectating && Phase == LocalPhase.Playing;
        /// <summary>La map est seulement montrée, en autoplay : il n'y a ni joueurs ni partie sur le serveur.</summary>
        public bool IsShowcasing => _showcase && IsSpectating;
        public Spectator Spectator { get; }
        /// <summary>Scène à plusieurs écrans, active seulement chez un client tournoi.</summary>
        public Stage Stage { get; }
        /// <summary>L'host spectateur a choisi la vue tournoi. Un client tournoi l'a toujours.</summary>
        public bool PrefersTournament { get; set; }
        /// <summary>Les parties suivies s'affichent avec un écran par participant.</summary>
        public bool UsesTournamentView => _session.Me is MemberInfo me && (me.IsTournament || (me.IsSpectator && PrefersTournament));
        /// <summary>Secondes avant le départ, ou null si tout le monde n'a pas fini de charger.</summary>
        public double? SecondsToGo => _goAt - Time.realtimeSinceStartupAsDouble;
        /// <summary>Le joueur a appuyé sur Échap : on lui propose d'abandonner.</summary>
        public bool ForfeitPrompt { get; private set; }

        public MatchRunner(Session session, MapLibrary maps)
        {
            _session = session;
            _maps = maps;
            Spectator = new Spectator(session);
            Stage = new Stage(Spectator);
            session.MatchLoading += OnMatchLoading;
            session.MatchStarting += OnMatchStarting;
            session.MatchOver += OnMatchOver;
            session.RoomChanged += OnRoomChanged;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static double Now => Time.realtimeSinceStartupAsDouble;

        // ---- Messages du serveur ----

        private void OnMatchLoading(MatchLoad m)
        {
            bool plays = m.Players.Contains(_session.PlayerId);
            // Un spectateur sans la map suit la partie par le tableau des scores.
            if (!plays && _maps.Status != MapStatus.Ready)
            {
                StopShowcase();
                return;
            }
            if (IsShowcasing)
            {
                _next = m;
                StopShowcase();
                return;
            }
            if (!plays && IsSpectating && _leaveAt != null)
            {
                _next = m; // le replay en retard se termine d'abord ; le serveur attend les spectateurs
                return;
            }
            Start(m, !plays);
        }

        private void Start(MatchLoad m, bool spectating, bool showcase = false)
        {
            _next = null;
            _spectating = spectating;
            _showcase = showcase;
            if (!showcase) _levelPath = _maps.LevelPath;
            Spectator.Reset(m.MatchId);
            _match = m;
            _goAt = _leaveAt = _reportAt = null;
            _pendingEnd = null;
            ForfeitPrompt = false;
            _hits = new List<HitInfo>();
            _counts = new int[JudgementRules.Count];
            _combo = _maxCombo = _hitCount = 0;
            Phase = LocalPhase.Launching;
            if (showcase) Stage.PrepareShowcase();
            else if (spectating && UsesTournamentView) PrepareStage(m);
            else Stage.Close();
            _delay = showcase ? 0 : Stage.Active ? Math.Max(MinTournamentDelay, Math.Min(MaxTournamentDelay, Main.Settings.TournamentDelay)) : Spectator.DefaultDelaySeconds;
            try { Launch(); }
            catch (Exception e)
            {
                Main.LogError(e);
                End(PlayStatus.Forfeit);
                if (showcase) Leave(); // aucune fin de partie ne viendra le faire
            }
        }

        // ---- Map montrée sans partie ----

        /// <summary>Joue une map en autoplay sur l'écran principal de la vue tournoi. À ne pas appeler pendant un chargement ou un retour au menu.</summary>
        public void StartShowcase(MapInfo map, string levelPath, RoomSettings settings)
        {
            if (_session.Room == null || Phase == LocalPhase.Launching || Phase == LocalPhase.Leaving || (IsPlayingOrLoading && !_showcase)) return;
            _levelPath = levelPath;
            Start(new MatchLoad { MatchId = -1, Map = map, Settings = settings, Players = new List<int>() }, spectating: true, showcase: true);
        }

        /// <summary>L'image disparaît tout de suite. Le jeu, lui, finit un chargement commencé avant d'accepter d'en faire un autre.</summary>
        public void StopShowcase()
        {
            if (!IsShowcasing) return;
            Stage.Close();
            _leaveAt = 0;
        }

        private bool IsChanging => Phase == LocalPhase.Launching && !_sceneLoaded;

        private void PrepareStage(MatchLoad m)
        {
            List<int> Side(Team team) => _session.Room.Members.Where(x => x.Team == team && m.Players.Contains(x.Id)).Select(x => x.Id).ToList();
            if (m.Settings.Teams) Stage.Prepare(Side(Team.Red), Side(Team.Blue));
            else
            {
                var ids = m.Players.OrderBy(id => id).ToList();
                int half = Stage.LeftCount(ids.Count);
                Stage.Prepare(ids.Take(half), ids.Skip(half));
            }
        }

        private void Launch()
        {
            _launchedAt = Time.realtimeSinceStartup;
            _sceneLoaded = false;
            LevelLauncher.Launch(_match.Map, _levelPath, _match.Settings, _spectating);
        }

        private void OnMatchStarting(MatchGo m)
        {
            if (_match == null || m.MatchId != _match.MatchId) return;
            // Le serveur n'attend pas indéfiniment les spectateurs : leur niveau peut encore être en train de charger.
            if (_spectating) _goAt = Now + m.DelayMs / 1000.0 + _delay;
            else if (Phase == LocalPhase.Waiting) _goAt = Now + m.DelayMs / 1000.0;
        }

        private void OnMatchOver(MatchResults results)
        {
            if (IsShowcasing) return; // partie suivie sans la map : elle ne concerne pas le niveau affiché
            if (IsSpectating && results != null)
            {
                // Le replay est en retard sur les joueurs : on le laisse montrer la fin avant les résultats.
                _leaveAt = Now + (Stage.Active ? Spectator.Delay + 1.5 : Math.Min(Spectator.Delay + 0.5, MaxOutroSeconds));
                return;
            }
            if (IsPlayingOrLoading) Phase = LocalPhase.Done;
            ForfeitPrompt = false;
            if (results == null) Leave(); // partie annulée : rien à afficher
        }

        private void OnRoomChanged()
        {
            if (_session.Room == null) Leave(); // exclu, déconnecté ou parti
        }

        // ---- Actions du joueur ----

        public void Forfeit()
        {
            End(PlayStatus.Forfeit);
            Leave();
        }

        /// <summary>Quitte le niveau multijoueur et revient au menu du jeu.</summary>
        public void Leave()
        {
            if (Phase == LocalPhase.None || Phase == LocalPhase.Leaving) return;
            Phase = LocalPhase.Leaving;
            _launchedAt = Time.realtimeSinceStartup;
            _next = null;
            Stage.Close();
            ForfeitPrompt = false;
            LevelLauncher.ReturnToMenu();
        }

        /// <summary>Le mod est désactivé.</summary>
        public void Abandon()
        {
            Leave();
            Stage.Dispose();
            Phase = LocalPhase.None;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        // ---- Boucle ----

        public void Update()
        {
            Stage.Update();
            if (Phase == LocalPhase.Leaving && Time.realtimeSinceStartup - _launchedAt > RelaunchDelay)
            {
                // Demande de retour ignorée par le jeu, comme pour un lancement.
                _launchedAt = Time.realtimeSinceStartup;
                LevelLauncher.LoadScene();
            }
            if (!IsPlayingOrLoading) return;
            LevelLauncher.Enforce(_match.Settings, IsReplaying);
            if (Phase == LocalPhase.Waiting) ReportLoaded();
            if (_spectating)
            {
                Spectator.Update();
                if (_leaveAt != null && Now >= _leaveAt && !(_showcase && IsChanging))
                {
                    if (_next != null) Start(_next, !_next.Players.Contains(_session.PlayerId));
                    else Leave();
                    return;
                }
            }

            if (Phase == LocalPhase.Launching && !_sceneLoaded && Time.realtimeSinceStartup - _launchedAt > RelaunchDelay)
            {
                // Le jeu ignore une demande de chargement faite pendant une transition d'écran.
                _launchedAt = Time.realtimeSinceStartup;
                LevelLauncher.LoadScene();
            }

            if (ForfeitPrompt && Input.GetKeyDown(KeyCode.Delete))
            {
                Forfeit();
                return;
            }

            if (Phase != LocalPhase.Playing || _spectating) return;
            if (_pendingEnd != null) End(_pendingEnd.Value);
            else if (Time.realtimeSinceStartup >= _nextSend) SendScore();
        }

        private void SendScore()
        {
            _nextSend = Time.realtimeSinceStartup + SendInterval;
            int count = Math.Min(_hits.Count, ProtocolInfo.MaxHitsPerUpdate);
            _session.Send(new ScoreUpdate { MatchId = _match.MatchId, Score = CurrentScore(), Hits = _hits.GetRange(0, count) });
            _hits.RemoveRange(0, count);
        }

        private void End(PlayStatus status)
        {
            if (!IsPlayingOrLoading) return;
            if (_spectating)
            {
                Stage.Close();
                Phase = LocalPhase.Done; // rien à déclarer au serveur : il reste le tableau des scores
                return;
            }
            bool started = Phase == LocalPhase.Playing;
            if (started) SendScore();
            var score = started ? CurrentScore() : new Score();
            if (status == PlayStatus.Finished) score.Progress = 1f;
            _session.Send(new PlayEnded { MatchId = _match.MatchId, Status = status, Score = score });
            Phase = LocalPhase.Done;
            ForfeitPrompt = false;
            _pendingEnd = null;
        }

        private Score CurrentScore()
        {
            var tracker = ADOBase.controller != null ? ADOBase.controller.playerOne?.marginTracker : null;
            bool any = tracker != null && _hitCount > 0;
            return new Score
            {
                Progress = any ? tracker.percentComplete : 0f,
                Accuracy = any ? tracker.percentAcc : 1f,
                XAccuracy = any ? tracker.percentXAcc : 1f,
                Combo = _combo,
                MaxCombo = _maxCombo,
                Counts = (int[])_counts.Clone()
            };
        }

        // ---- Événements du jeu (appelés par les patches) ----

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            if (Phase == LocalPhase.Launching)
            {
                if (_sceneLoaded && scene.name == GCNS.sceneCustomLevelSelect)
                {
                    // Le jeu a ouvert le niveau puis l'a refusé : inutile de faire attendre toute la room.
                    _session.Notify("The game refused to open this map. It may need the Neo Cosmos DLC.");
                    if (_spectating && !_showcase) _session.Send(new LevelLoaded { MatchId = _match.MatchId }); // le départ n'a plus à nous attendre
                    End(PlayStatus.Forfeit);
                    Leave();
                    return;
                }
                // Un retour au menu encore en cours peut aboutir après le lancement : ce n'est pas le niveau, Update relancera.
                if (scene.name != GCNS.sceneLevelSelect) _sceneLoaded = true;
            }
            else if (Phase == LocalPhase.Leaving || Phase == LocalPhase.Done) Phase = LocalPhase.None;
            else if (Phase == LocalPhase.Waiting || Phase == LocalPhase.Playing)
            {
                // Le joueur a quitté le niveau par un moyen non prévu : c'est un abandon, sans le ramener de force au menu.
                End(PlayStatus.Forfeit);
                SpectatorComfort.Exit();
                Phase = LocalPhase.None;
            }
        }

        /// <summary>Le jeu affiche « appuie sur une touche pour commencer ».</summary>
        internal void OnLevelWaiting()
        {
            if (Phase != LocalPhase.Launching || !_sceneLoaded) return;
            Phase = LocalPhase.Waiting;
            _reportAt = Now + (_spectating ? MaxSongSeconds : 0);
            ReportLoaded();
        }

        /// <summary>Le départ attend aussi les spectateurs, et leur musique.</summary>
        private void ReportLoaded()
        {
            if (_reportAt == null || (Now < _reportAt && !SpectatorComfort.SongReady)) return;
            _reportAt = null;
            if (_showcase) _goAt = Now + 1; // personne d'autre à attendre
            else _session.Send(new LevelLoaded { MatchId = _match.MatchId });
        }

        /// <summary>Remplace l'appui sur une touche : vrai au moment exact du départ commun.</summary>
        internal bool ConsumeGo()
        {
            if (Phase != LocalPhase.Waiting || _goAt == null || Now < _goAt) return false;
            Phase = LocalPhase.Playing;
            _nextSend = 0;
            Spectator.Delay = _delay + (Now - _goAt.Value);
            return true;
        }

        internal void OnHit(HitMargin margin, double ms, int floor, bool landed)
        {
            if (Phase != LocalPhase.Playing || _spectating || !TryConvert(margin, out var judgement)) return;
            _hitCount++;
            _counts[(int)judgement]++;
            _combo = JudgementRules.KeepsCombo(judgement) ? _combo + 1 : 0;
            _maxCombo = Math.Max(_maxCombo, _combo);
            _hits.Add(new HitInfo { J = judgement, Ms = (float)Math.Round(ms, 1), F = floor, L = landed });
        }

        /// <summary>Différé à la prochaine frame : le jeu met encore à jour ses compteurs pendant l'appel.</summary>
        internal void OnLevelEnded(PlayStatus status)
        {
            if (Phase != LocalPhase.Playing) return;
            if (_showcase) _leaveAt = _leaveAt ?? Now + ShowcaseOutroSeconds;
            else if (!_spectating && _pendingEnd == null) _pendingEnd = status;
        }

        internal void TogglePrompt()
        {
            ForfeitPrompt = IsPlayingOrLoading && !_spectating && !ForfeitPrompt;
        }

        /// <summary>Faux pour ce qui n'est pas une frappe du joueur (tuiles automatiques, demi-tours...).</summary>
        private static bool TryConvert(HitMargin margin, out Judgement judgement)
        {
            switch (margin)
            {
                case HitMargin.TooEarly: judgement = Judgement.TooEarly; return true;
                case HitMargin.VeryEarly: judgement = Judgement.VeryEarly; return true;
                case HitMargin.EarlyPerfect: judgement = Judgement.EarlyPerfect; return true;
                case HitMargin.PerfectMinus: judgement = Judgement.PerfectMinus; return true;
                case HitMargin.XPerfect: judgement = Judgement.XPerfect; return true;
                case HitMargin.PerfectPlus: judgement = Judgement.PerfectPlus; return true;
                case HitMargin.LatePerfect: judgement = Judgement.LatePerfect; return true;
                case HitMargin.VeryLate: judgement = Judgement.VeryLate; return true;
                case HitMargin.TooLate: judgement = Judgement.TooLate; return true;
                case HitMargin.FailMiss: judgement = Judgement.Miss; return true;
                case HitMargin.FailOverload: judgement = Judgement.Overload; return true;
                default: judgement = default; return false;
            }
        }
    }
}
