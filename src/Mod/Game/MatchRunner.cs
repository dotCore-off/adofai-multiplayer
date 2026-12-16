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
        /// <summary>No match, or a match followed only through the scoreboard.</summary>
        None,
        Launching,
        /// <summary>The level is loaded and waits for the common start.</summary>
        Waiting,
        Playing,
        /// <summary>Finished, eliminated or forfeited: waits for the others, then for the menu.</summary>
        Done,
        /// <summary>Back to the menu: the level stays locked until the scene changes.</summary>
        Leaving
    }

    /// <summary>The match as seen by the local player: launch, synchronized start, hits and score, or replay for a spectator.</summary>
    public sealed class MatchRunner
    {
        private const float SendInterval = 0.1f;
        private const float RelaunchDelay = 8f;
        private const double MaxOutroSeconds = 4;
        /// <summary>A missing or unreadable song must not block the start.</summary>
        private const double MaxSongSeconds = 15;
        /// <summary>Limits of the tournament view delay, in seconds. The server waits for spectators longer than the maximum.</summary>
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
        /// <summary>The level on screen belongs to a multiplayer match: the game must not pause, restart or save.</summary>
        public bool OwnsLevel => Phase != LocalPhase.None;
        public bool IsPlayingOrLoading => Phase == LocalPhase.Launching || Phase == LocalPhase.Waiting || Phase == LocalPhase.Playing;
        /// <summary>The level on screen replays the hits of a player and sends nothing.</summary>
        public bool IsSpectating => _spectating && IsPlayingOrLoading;
        /// <summary>The replay is running, not just loading.</summary>
        public bool IsReplaying => _spectating && Phase == LocalPhase.Playing;
        /// <summary>The map is only shown, in autoplay: no players, and no match on the server.</summary>
        public bool IsShowcasing => _showcase && IsSpectating;
        public Spectator Spectator { get; }
        /// <summary>Stage with several screens, active only on a tournament client.</summary>
        public Stage Stage { get; }
        /// <summary>The spectating host chose the tournament view. A tournament client always has it.</summary>
        public bool PrefersTournament { get; set; }
        /// <summary>Matches are followed with one screen per player.</summary>
        public bool UsesTournamentView => _session.Me is MemberInfo me && (me.IsTournament || (me.IsSpectator && PrefersTournament));
        /// <summary>Seconds before the start, or null while someone is still loading.</summary>
        public double? SecondsToGo => _goAt - Time.realtimeSinceStartupAsDouble;
        /// <summary>The player pressed Escape: offer to give up.</summary>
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

        // ---- Server messages ----

        private void OnMatchLoading(MatchLoad m)
        {
            bool plays = m.Players.Contains(_session.PlayerId);
            // A spectator without the map follows the match on the scoreboard.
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
                _next = m; // the late replay ends first; the server waits for spectators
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
                if (showcase) Leave(); // no end of match will do it
            }
        }

        // ---- Map shown without a match ----

        /// <summary>Plays a map in autoplay on the main screen of the tournament view. Not to be called while loading or going back to the menu.</summary>
        public void StartShowcase(MapInfo map, string levelPath, RoomSettings settings)
        {
            if (_session.Room == null || Phase == LocalPhase.Launching || Phase == LocalPhase.Leaving || (IsPlayingOrLoading && !_showcase)) return;
            _levelPath = levelPath;
            Start(new MatchLoad { MatchId = -1, Map = map, Settings = settings, Players = new List<int>() }, spectating: true, showcase: true);
        }

        /// <summary>The picture goes away at once, but the game finishes the current load before accepting another.</summary>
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
            // The server doesn't wait for spectators forever: their level may still be loading.
            if (_spectating) _goAt = Now + m.DelayMs / 1000.0 + _delay;
            else if (Phase == LocalPhase.Waiting) _goAt = Now + m.DelayMs / 1000.0;
        }

        private void OnMatchOver(MatchResults results)
        {
            if (IsShowcasing) return; // match followed without the map: not about the level on screen
            if (IsSpectating && results != null)
            {
                // The replay runs behind the players: let it show the end before the results.
                _leaveAt = Now + (Stage.Active ? Spectator.Delay + 1.5 : Math.Min(Spectator.Delay + 0.5, MaxOutroSeconds));
                return;
            }
            if (IsPlayingOrLoading) Phase = LocalPhase.Done;
            ForfeitPrompt = false;
            if (results == null) Leave(); // cancelled match: nothing to show
        }

        private void OnRoomChanged()
        {
            if (_session.Room == null) Leave(); // kicked, disconnected or gone
        }

        // ---- Player actions ----

        public void Forfeit()
        {
            End(PlayStatus.Forfeit);
            Leave();
        }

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

        /// <summary>The mod is turned off.</summary>
        public void Abandon()
        {
            Leave();
            Stage.Dispose();
            Phase = LocalPhase.None;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        // ---- Loop ----

        public void Update()
        {
            Stage.Update();
            if (Phase == LocalPhase.Leaving && Time.realtimeSinceStartup - _launchedAt > RelaunchDelay)
            {
                // The game ignored the request, as it can for a launch.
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
                // The game ignores a load requested during a screen transition.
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
                Phase = LocalPhase.Done; // nothing to tell the server: the scoreboard remains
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

        // ---- Game events (called by the patches) ----

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            if (Phase == LocalPhase.Launching)
            {
                if (_sceneLoaded && scene.name == GCNS.sceneCustomLevelSelect)
                {
                    // The game opened the level, then refused it: don't keep the whole room waiting.
                    _session.Notify("The game refused to open this map. It may need the Neo Cosmos DLC.");
                    if (_spectating && !_showcase) _session.Send(new LevelLoaded { MatchId = _match.MatchId }); // the start no longer has to wait for us
                    End(PlayStatus.Forfeit);
                    Leave();
                    return;
                }
                // A return to the menu may complete after the launch: this isn't the level, and Update will try again.
                if (scene.name != GCNS.sceneLevelSelect) _sceneLoaded = true;
            }
            else if (Phase == LocalPhase.Leaving || Phase == LocalPhase.Done) Phase = LocalPhase.None;
            else if (Phase == LocalPhase.Waiting || Phase == LocalPhase.Playing)
            {
                // The player left the level in an unexpected way: forfeit, without forcing them back to the menu.
                End(PlayStatus.Forfeit);
                SpectatorComfort.Exit();
                Phase = LocalPhase.None;
            }
        }

        /// <summary>The game shows "press any key to start".</summary>
        internal void OnLevelWaiting()
        {
            if (Phase != LocalPhase.Launching || !_sceneLoaded) return;
            Phase = LocalPhase.Waiting;
            _reportAt = Now + (_spectating ? MaxSongSeconds : 0);
            ReportLoaded();
        }

        /// <summary>The start also waits for spectators, and for their song.</summary>
        private void ReportLoaded()
        {
            if (_reportAt == null || (Now < _reportAt && !SpectatorComfort.SongReady)) return;
            _reportAt = null;
            if (_showcase) _goAt = Now + 1; // no one else to wait for
            else _session.Send(new LevelLoaded { MatchId = _match.MatchId });
        }

        /// <summary>Stands for the key press: true at the exact time of the common start.</summary>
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

        /// <summary>
        /// Delayed to the next frame, as the game is still updating its counters. A spectator waits for the end of the match, and a showcased map
        /// stays on screen until it is stopped.
        /// </summary>
        internal void OnLevelEnded(PlayStatus status)
        {
            if (Phase == LocalPhase.Playing && !_spectating && _pendingEnd == null) _pendingEnd = status;
        }

        internal void TogglePrompt()
        {
            ForfeitPrompt = IsPlayingOrLoading && !_spectating && !ForfeitPrompt;
        }

        /// <summary>False for what isn't a hit of the player (automatic tiles, U-turns…).</summary>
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
