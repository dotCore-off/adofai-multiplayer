using System;
using System.Collections.Generic;
using System.Linq;
using TournoiDelom.Protocol;

namespace TournoiDelom.Net
{
    /// <summary>Situations proposées par l'outil de debug de l'interface.</summary>
    public enum DemoScene
    {
        WaitingRoom, LiveScores, YouWin, YouLose, TeamWinsMap, TeamWinsMatch, TeamLosesMatch,
        ViewWaiting, ViewLive, ViewMapResult, ViewRedWins, ViewBlueWins, ViewNoTeams, ViewMappool, ViewShowcase
    }

    /// <summary>
    /// Faux serveur de l'outil de debug : une room, des joueurs et des scores inventés, sans réseau. Il n'annonce jamais de
    /// partie à charger : aucun niveau n'est lancé. Il répond aux actions qui ont un effet visible (emotes, roulette, points...).
    /// </summary>
    public sealed class DemoServer
    {
        public const int PlayerId = 1, MinPlayers = 2, MaxPlayers = 8;
        private const int TickMs = 100, HitsPerSecond = 5, LiveSeconds = 40;

        private static readonly string[] Names = { "You", "Nova", "Pixel", "Comet", "Echo", "Mochi", "Zed", "Luna" };

        private readonly Action<Message> _send;
        private readonly Random _random = new Random();
        private readonly List<PlayerScore> _live = new List<PlayerScore>();
        private RoomInfo _room;
        private int _matchId;
        private double _nextTick, _nextReady, _countdownEnd;
        private const double ReadySeconds = 2, CountdownSeconds = 3;

        public DemoServer(Action<Message> send) { _send = send; }

        public static bool IsTournament(DemoScene scene) => scene >= DemoScene.ViewWaiting;

        public void Show(DemoScene scene, int players)
        {
            players = Math.Max(MinPlayers, Math.Min(MaxPlayers, players));
            bool view = IsTournament(scene), live = scene == DemoScene.LiveScores || scene == DemoScene.ViewLive;
            bool teams = scene != DemoScene.YouWin && scene != DemoScene.YouLose && scene != DemoScene.ViewNoTeams;
            _live.Clear();
            _room = new RoomInfo
            {
                Id = "DEMO2", Name = "UI preview", MaxPlayers = MaxPlayers, Phase = live ? RoomPhase.Playing : RoomPhase.Lobby, ManualStart = true,
                // Ni officielle ni du Workshop : elle ne peut pas correspondre à une map du joueur.
                Map = new MapInfo { Kind = MapKind.Custom, Id = "preview map", Title = "Preview Song", Artist = "Some Artist", Author = "Some Mapper", Hash = new string('0', 64) },
                Settings = new RoomSettings { Teams = teams, BestOf = 5 },
                Red = new TeamInfo { Name = "Team Red", Points = 1 }, Blue = new TeamInfo { Name = "Team Blue", Points = 1 }
            };
            if (scene == DemoScene.ViewShowcase) _room.Map = null; // montre la première map du mappool
            _nextReady = 0;
            // Dans la vue tournoi, le joueur local est un host spectateur : il a toutes les commandes.
            if (view) _room.Members.Add(new MemberInfo { Id = PlayerId, Name = "You", IsHost = true, IsSpectator = true, MapStatus = MapStatus.Ready });
            for (int i = 0; i < players; i++)
                _room.Members.Add(new MemberInfo
                {
                    Id = view ? i + 2 : i + 1, Name = view && i == 0 ? "Astro" : Names[i], IsHost = !view && i == 0, Team = i % 2 == 0 ? Team.Red : Team.Blue,
                    MapStatus = MapStatus.Ready, IsReady = i % 3 != 0 || (!view && i == 0), PingMs = 20 + _random.Next(40)
                });

            MatchResults results = null;
            switch (scene)
            {
                case DemoScene.YouWin: results = Results(Team.Red, first: PlayerId); break;
                case DemoScene.YouLose: results = Results(Team.Red, last: PlayerId); break;
                case DemoScene.ViewNoTeams: results = Results(Team.Red); break;
                case DemoScene.TeamWinsMap:
                case DemoScene.ViewMapResult: results = Results(Team.Red); break;
                case DemoScene.TeamWinsMatch:
                case DemoScene.ViewRedWins: results = Results(Team.Red, final: true); break;
                case DemoScene.TeamLosesMatch:
                case DemoScene.ViewBlueWins: results = Results(Team.Blue, final: true); break;
            }
            if (live)
                foreach (var m in _room.Members.Where(m => !m.IsSpectator))
                    _live.Add(new PlayerScore { PlayerId = m.Id, Name = m.Name, Team = m.Team, Status = PlayStatus.Playing });

            Publish();
            _send(new ChatMessage { Text = "This is a preview: nothing here is sent to a server." });
            _send(new ChatMessage { PlayerId = _room.Members.Last().Id, Name = _room.Members.Last().Name, Text = "gg everyone! :party:" });
            if (results != null) _send(results);
        }

        private void Publish()
        {
            var players = _room.Members.Where(m => !m.IsSpectator).ToList();
            bool waiting = _room.Phase == RoomPhase.Lobby && _room.Map != null && players.Count > 0;
            _room.CanStart = waiting && players.TrueForAll(m => m.IsReady);
            _room.CanForceStart = waiting;
            _send(new RoomState { Room = _room });
        }

        // ---- Résultats ----

        private MatchResults Results(Team winner, int first = 0, int last = 0, bool final = false)
        {
            bool teams = _room.Settings.Teams;
            var ranking = _room.Members.Where(m => !m.IsSpectator)
                .OrderBy(m => m.Id == first ? 0 : m.Id == last ? 3 : teams && m.Team != winner ? 2 : 1).ThenBy(_ => _random.Next())
                .Select((m, i) => new RankedScore { Rank = i + 1, PlayerId = m.Id, Name = m.Name, Team = teams ? m.Team : Team.None, Status = PlayStatus.Finished, Score = Score(i) })
                .ToList();
            // Assez de joueurs : le dernier est éliminé, pour montrer aussi cet affichage.
            if (ranking.Count > 2)
            {
                var out_ = ranking[ranking.Count - 1];
                out_.Status = PlayStatus.Failed;
                out_.Score.Progress = 0.15f + 0.84f * (float)_random.NextDouble();
            }
            foreach (var r in ranking) r.IsWinner = teams ? r.Team == winner : r.Rank == 1;
            var players = ranking.Select(r => new PlayerScore { PlayerId = r.PlayerId, Team = r.Team, Status = r.Status, Score = r.Score }).ToList();
            if (teams)
            {
                (winner == Team.Red ? _room.Red : _room.Blue).Points = final ? _room.Settings.PointsToWin : 2;
            }
            return new MatchResults
            {
                MatchId = ++_matchId, Map = _room.Map, Settings = _room.Settings, Ranking = ranking, Winner = teams ? winner : Team.None, IsFinal = teams && final,
                RedPoints = _room.Red.Points, BluePoints = _room.Blue.Points,
                RedScore = TeamRules.Score(players, Team.Red, WinCondition.XAccuracy), BlueScore = TeamRules.Score(players, Team.Blue, WinCondition.XAccuracy)
            };
        }

        /// <summary>Un score d'autant plus bas que le rang est élevé, avec un style de jeu tiré au hasard.</summary>
        private Score Score(int rank)
        {
            const int hits = 400;
            var counts = new int[JudgementRules.Count];
            int good = (int)(hits * Math.Max(0.1, 0.82 - rank * 0.09 - 0.05 * _random.NextDouble()));
            counts[(int)Judgement.XPerfect] = good;
            double early = _random.NextDouble();
            for (int i = good; i < hits; i++) counts[(int)Judge(early, _random.Next(10))]++;
            counts[(int)Judgement.Miss] = _random.Next(4) == 0 ? 5 + _random.Next(15) : _random.Next(3);
            return new Score
            {
                Progress = 1, XAccuracy = 0.985f - rank * 0.035f - 0.01f * (float)_random.NextDouble(), Accuracy = 0.998f - rank * 0.02f,
                MaxCombo = _random.Next(40, 260), Counts = counts
            };
        }

        private Judgement Judge(double early, int quality)
        {
            bool before = _random.NextDouble() < early;
            if (quality < 6) return before ? Judgement.PerfectMinus : Judgement.PerfectPlus;
            if (quality < 9) return before ? Judgement.EarlyPerfect : Judgement.LatePerfect;
            return before ? Judgement.VeryEarly : Judgement.VeryLate;
        }

        // ---- Partie en cours ----

        /// <param name="now">Secondes.</param>
        public void Update(double now)
        {
            UpdateLobby(now);
            if (_live.Count == 0 || now < _nextTick) return;
            _nextTick = now + TickMs / 1000.0;
            foreach (var p in _live)
            {
                var s = p.Score;
                s.Progress += (float)TickMs / 1000 / LiveSeconds;
                if (s.Progress >= 1) s = p.Score = new Score(); // recommence : la démo n'a pas de fin
                p.NewHits = new List<HitInfo>();
                if (_random.NextDouble() < HitsPerSecond * TickMs / 1000.0)
                {
                    var j = _random.Next(3) > 0 ? Judgement.XPerfect : Judge(0.5, _random.Next(10));
                    float ms = (float)_random.NextDouble() * 60;
                    bool before = j == Judgement.PerfectMinus || j == Judgement.EarlyPerfect || j == Judgement.VeryEarly || (j == Judgement.XPerfect && _random.Next(2) == 0);
                    p.NewHits.Add(new HitInfo { J = j, Ms = (j == Judgement.XPerfect ? ms / 4 : ms) * (before ? -1 : 1), L = true });
                    s.Counts[(int)j]++;
                    s.Combo = JudgementRules.KeepsCombo(j) ? s.Combo + 1 : 0;
                    s.MaxCombo = Math.Max(s.MaxCombo, s.Combo);
                }
                int total = Math.Max(1, s.Counts.Sum());
                s.XAccuracy = (float)(s.Counts[(int)Judgement.XPerfect] + 0.75 * (total - s.Counts[(int)Judgement.XPerfect])) / total;
                s.Accuracy = Math.Min(1, s.XAccuracy + 0.02f);
            }
            _send(new Scoreboard { MatchId = _matchId, Scores = _live });
        }

        /// <summary>Les faux joueurs se déclarent prêts l'un après l'autre. Le compte à rebours ne mène à rien.</summary>
        private void UpdateLobby(double now)
        {
            if (_room.StartsInMs != null)
            {
                if (_countdownEnd <= 0) _countdownEnd = now + CountdownSeconds;
                else if (now >= _countdownEnd) Countdown(false);
                return;
            }
            var late = _room.Phase == RoomPhase.Lobby && _room.Map != null ? _room.Members.Find(m => !m.IsSpectator && !m.IsReady && m.Id != PlayerId) : null;
            if (late == null) _nextReady = 0;
            else if (_nextReady <= 0) _nextReady = now + ReadySeconds;
            else if (now >= _nextReady)
            {
                _nextReady = 0;
                late.IsReady = true;
                Publish();
            }
        }

        private void Countdown(bool on)
        {
            _room.StartsInMs = on ? (int)(CountdownSeconds * 1000) : (int?)null;
            _countdownEnd = 0;
            Publish();
        }

        // ---- Actions du joueur ----

        /// <summary>Faux si le joueur quitte la démo.</summary>
        public bool Receive(Message message)
        {
            switch (message)
            {
                case LeaveRoom _: return false;
                case SendEmote m: _send(new EmoteMessage { PlayerId = m.PlayerId, Emote = m.Emote }); break;
                case SendChat m when Roll.TryParse(m.Text, out int min, out int max, out string error):
                    if (error != null) _send(new ServerError { Text = error });
                    else _send(new ChatMessage { Text = Roll.Result("You", _random.Next(min, max + 1), min, max) });
                    break;
                case SendChat m: _send(new ChatMessage { PlayerId = PlayerId, Name = "You", Text = m.Text }); break;
                case SpinRoulette m when m.Titles != null && m.Titles.Count >= 2:
                    _room.Map = null;
                    Publish();
                    _send(new Roulette { Titles = m.Titles, Winner = _random.Next(m.Titles.Count) });
                    break;
                case SetMap m:
                    _room.Map = m.Map;
                    Publish();
                    break;
                case SetSettings m:
                    _room.Settings = m.Settings;
                    Publish();
                    break;
                case SetTeamInfo m:
                    var team = m.Team == Team.Red ? _room.Red : _room.Blue;
                    if (!string.IsNullOrEmpty(m.Name)) team.Name = m.Name;
                    team.Points = Math.Max(0, Math.Min(_room.Settings.PointsToWin, m.Points));
                    Publish();
                    break;
                case SetHost m:
                    foreach (var x in _room.Members) x.IsHost = x.Id == m.PlayerId;
                    Publish();
                    break;
                case SetSpectator m:
                    _room.Members.Find(x => x.Id == PlayerId).IsSpectator = m.Spectator;
                    Publish();
                    break;
                case SetReady m:
                    _room.Members.Find(x => x.Id == PlayerId).IsReady = m.Ready;
                    Publish();
                    break;
                case StartMatch m:
                    if (m.Cancel) Countdown(false);
                    else if (m.Force ? _room.CanForceStart : _room.CanStart) Countdown(true);
                    break;
                case SetTeam m:
                    var member = _room.Members.Find(x => x.Id == m.PlayerId);
                    if (member != null) member.Team = m.Team;
                    Publish();
                    break;
                case StopMatch _:
                    _live.Clear();
                    _room.Phase = RoomPhase.Lobby;
                    Publish();
                    break;
            }
            return true;
        }
    }
}
