using System.Security.Cryptography;
using System.Text;
using TournoiDelom.Protocol;

namespace TournoiDelom.Server;

public sealed class Member
{
    public Session Session;
    public string Name;
    public bool IsSpectator;
    public bool IsTournament;
    public Team Team;
    public bool IsReady;
    public MapStatus MapStatus;
    public float MapProgress;
    public int Id => Session.Id;
}

public sealed class Match
{
    public int Id;
    public MapInfo Map;
    public RoomSettings Settings;
    public long LoadDeadline;
    /// <summary>Spectateurs dont le niveau charge encore : le départ les attend, pour que leur vue soit complète.</summary>
    public readonly HashSet<int> Watchers = new();
    public long? WatchersDeadline;
    public bool Stopped;
    public readonly List<PlayerScore> Players = new();

    public PlayerScore Find(int playerId) => Players.Find(p => p.PlayerId == playerId);
    public static bool IsDone(PlayerScore p) => p.Status is PlayStatus.Finished or PlayStatus.Failed or PlayStatus.Forfeit;
}

/// <summary>État et règles d'une room. Utilisé depuis un seul fil d'exécution (voir <see cref="Hub"/>).</summary>
public sealed class Room
{
    public const int StartCountdownMs = 3000;
    public const int LoadTimeoutMs = 120_000;
    public const int GoDelayMs = 3000;
    /// <summary>Attente maximale des spectateurs une fois tous les joueurs chargés.</summary>
    public const int WatchersTimeoutMs = 20_000;

    private readonly byte[] _passwordSalt = RandomNumberGenerator.GetBytes(16);
    private readonly byte[] _passwordHash;
    private readonly HashSet<int> _kicked = new();
    private int _nextMatchId = 1;
    private long? _startsAt;
    /// <summary>Le compte à rebours en cours n'attend personne.</summary>
    private bool _forced;
    private long _rouletteEnd;

    public string Id { get; }
    public string Name { get; }
    public int MaxPlayers { get; }
    public bool IsPrivate => _passwordHash != null;
    public List<Member> Members { get; } = new();
    /// <summary>Membres comptés dans l'effectif (sans les clients tournoi).</summary>
    public int PlayerCount => Members.Count(m => !m.IsTournament);
    public TeamInfo Red { get; } = new() { Name = "Team Red" };
    public TeamInfo Blue { get; } = new() { Name = "Team Blue" };
    public Member Host { get; private set; }
    public MapInfo Map { get; private set; }
    public RoomSettings Settings { get; private set; }
    public RoomPhase Phase { get; private set; }
    public Match Match { get; private set; }
    /// <summary>Vrai quand l'état doit être rediffusé aux membres.</summary>
    public bool Dirty { get; set; }

    public Room(string id, string name, int maxPlayers, string password, RoomSettings settings)
    {
        Id = id;
        Name = name;
        MaxPlayers = maxPlayers;
        Settings = settings;
        if (password != null) _passwordHash = HashPassword(password);
    }

    private byte[] HashPassword(string password) =>
        SHA256.HashData([.. _passwordSalt, .. Encoding.UTF8.GetBytes(password)]);

    public bool CheckPassword(string password) =>
        !IsPrivate || CryptographicOperations.FixedTimeEquals(HashPassword(password ?? ""), _passwordHash);

    public bool WasKicked(int playerId) => _kicked.Contains(playerId);

    public Member Find(int playerId) => Members.Find(m => m.Id == playerId);

    public void Add(Session session, bool tournament = false)
    {
        var member = new Member { Session = session, Name = UniqueName(session.Name), IsTournament = tournament, IsSpectator = tournament };
        Announce(member.Name + (tournament ? " joined as a tournament client." : " joined the room."));
        if (!tournament)
        {
            member.Team = TeamSize(Team.Blue) < TeamSize(Team.Red) ? Team.Blue : Team.Red;
            Host ??= member;
        }
        Members.Add(member);
        if (!_forced) _startsAt = null; // le nouveau venu n'est pas prêt
        Dirty = true;
    }

    private int TeamSize(Team team) => Members.Count(m => !m.IsSpectator && m.Team == team);

    private string UniqueName(string name)
    {
        string candidate = name;
        for (int i = 2; Members.Exists(m => string.Equals(m.Name, candidate, StringComparison.OrdinalIgnoreCase)); i++)
            candidate = $"{name} ({i})";
        return candidate;
    }

    public void Remove(int playerId, long now, string verb = "left the room")
    {
        var member = Find(playerId);
        if (member == null) return;
        Members.Remove(member);
        Announce($"{member.Name} {verb}.");
        if (Host == member)
        {
            Host = Members.Find(m => !m.IsTournament);
            StopCountdown(); // le nouvel host décide à son tour
            if (Host != null) Announce(Host.Name + " is now the host.");
        }

        var entry = Match?.Find(playerId);
        if (entry != null && !Match.IsDone(entry)) entry.Status = PlayStatus.Forfeit;
        Match?.Watchers.Remove(playerId);

        Dirty = true;
        Evaluate(now);
    }

    public void Kick(int playerId, long now)
    {
        _kicked.Add(playerId);
        Remove(playerId, now, "was kicked by the host");
    }

    private void Announce(string text) => Broadcast(new ChatMessage { Text = text });

    public string SetMap(MapInfo map)
    {
        if (Phase != RoomPhase.Lobby) return "A match is in progress.";
        NewMatchIfOver();
        // La même map choisie deux fois : les joueurs l'ont déjà signalée et ne le referont pas.
        if (map?.Key != Map?.Key)
            foreach (var m in Members)
            {
                m.MapStatus = MapStatus.Unknown;
                m.MapProgress = 0;
            }
        Map = map;
        ResetReady();
        return null;
    }

    /// <summary>Retire la map de la room et en tire une autre. Personne ne peut être prêt avant que l'host l'ait mise en place.</summary>
    public string SpinRoulette(List<string> titles, long now)
    {
        if (now < _rouletteEnd) return "The roulette is already spinning.";
        string error = SetMap(null);
        if (error != null) return error;
        _rouletteEnd = now + ProtocolInfo.RouletteMs;
        Broadcast(new Roulette { Titles = titles, Winner = RandomNumberGenerator.GetInt32(titles.Count) });
        return null;
    }

    /// <summary>La rencontre a été gagnée : la map suivante en commence une autre.</summary>
    private void NewMatchIfOver()
    {
        if (!Settings.Teams || Math.Max(Red.Points, Blue.Points) < Settings.PointsToWin) return;
        Red.Points = Blue.Points = 0;
        Announce("New match: the score is back to 0 - 0.");
        Dirty = true;
    }

    public string SetSettings(RoomSettings settings)
    {
        if (Phase != RoomPhase.Lobby) return "A match is in progress.";
        Settings = settings;
        Red.Points = Math.Min(Red.Points, settings.PointsToWin);
        Blue.Points = Math.Min(Blue.Points, settings.PointsToWin);
        ResetReady();
        return null;
    }

    public string SetTeam(Member by, int playerId, Team team)
    {
        if (Phase != RoomPhase.Lobby) return "A match is in progress.";
        if (team is not (Team.Red or Team.Blue)) return "Unknown team.";
        var target = Find(playerId);
        if (target == null || target.IsTournament) return "Player not found.";
        if (target != by && by != Host) return "Only the host can move other players.";
        target.Team = team;
        Dirty = true;
        return null;
    }

    public string SetTeamInfo(Team team, string name, int points)
    {
        if (team is not (Team.Red or Team.Blue)) return "Unknown team.";
        var info = team == Team.Red ? Red : Blue;
        name = Validation.Text(name, ProtocolInfo.TeamNameMaxLength);
        if (name.Length > 0) info.Name = name;
        info.Points = Math.Clamp(points, 0, Settings.PointsToWin);
        Dirty = true;
        return null;
    }

    /// <summary>Permis aussi pendant une partie : rien de ce qui est en cours ne dépend de l'host.</summary>
    public string SetHost(int playerId)
    {
        var target = Find(playerId);
        if (target == null || target == Host) return "Player not found.";
        if (target.IsTournament) return "A tournament client can't be the host.";
        Host = target;
        StopCountdown();
        Announce(Host.Name + " is now the host.");
        Dirty = true;
        return null;
    }

    public string SetSpectator(Member member, bool spectator, long now)
    {
        if (Phase != RoomPhase.Lobby) return "A match is in progress.";
        if (member.IsTournament) return "A tournament client can't play.";
        if (member.IsSpectator == spectator) return null;
        member.IsSpectator = spectator;
        member.IsReady = false;
        Dirty = true;
        Evaluate(now);
        return null;
    }

    public string SetReady(Member member, bool ready, long now)
    {
        if (Phase != RoomPhase.Lobby) return "A match is in progress.";
        if (ready)
        {
            if (member.IsSpectator) return "Spectators don't need to be ready.";
            if (Map == null) return "The host hasn't picked a map yet.";
            if (member.MapStatus != MapStatus.Ready) return "You don't have the map yet.";
        }
        member.IsReady = ready;
        Dirty = true;
        Evaluate(now);
        return null;
    }

    public void ReportMap(Member member, string key, MapStatus status, float progress, long now)
    {
        if (Map == null || Map.Key != key) return; // rapport sur une map déjà remplacée
        member.MapStatus = status;
        member.MapProgress = progress;
        if (status != MapStatus.Ready) member.IsReady = false;
        Dirty = true;
        Evaluate(now);
    }

    private void ResetReady()
    {
        foreach (var m in Members) m.IsReady = false;
        StopCountdown();
        Dirty = true;
    }

    // ---- Départ ----

    /// <summary>Lancé par l'host, sauf si son mod est trop ancien pour avoir le bouton.</summary>
    private bool ManualStart => Host?.Session.StartsManually == true;

    /// <summary>L'host est prêt dès qu'il a la map : c'est lui qui lance.</summary>
    private bool IsReady(Member m) => m.IsReady || (ManualStart && m == Host && !m.IsSpectator && Map != null && m.MapStatus == MapStatus.Ready);

    private List<Member> Players => Members.FindAll(m => !m.IsSpectator);

    /// <summary>Joueurs d'une partie lancée sans attendre : sans la map, ils ne feraient que retarder les autres.</summary>
    private List<Member> PlayersWithMap => Map == null ? [] : Members.FindAll(m => !m.IsSpectator && m.MapStatus == MapStatus.Ready);

    /// <summary>Un client tournoi qui récupère encore la map ne verrait rien : on l'attend aussi.</summary>
    private bool ViewIsWaiting => Members.Exists(m => m.IsTournament && m.MapStatus is MapStatus.Unknown or MapStatus.Checking or MapStatus.Downloading);

    private bool EveryoneReady => Map != null && Players is { Count: > 0 } players && players.TrueForAll(IsReady) && !ViewIsWaiting;

    private void StopCountdown()
    {
        if (_startsAt != null) Dirty = true;
        _startsAt = null;
        _forced = false;
    }

    public string Start(bool force, bool cancel, long now)
    {
        if (Phase != RoomPhase.Lobby) return "A match is in progress.";
        if (cancel)
        {
            StopCountdown();
            return null;
        }
        if (Map == null) return "Choose a map first.";
        if (force)
        {
            if (PlayersWithMap.Count == 0) return "No player has the map yet.";
        }
        else if (_startsAt != null) return null;
        else if (Players.Count == 0) return "There is no player in the room.";
        else if (!Players.TrueForAll(IsReady)) return "Some players aren't ready yet.";
        else if (ViewIsWaiting) return "The tournament view doesn't have the map yet.";
        _forced = force;
        _startsAt ??= now + StartCountdownMs;
        Dirty = true;
        return null;
    }

    public void LevelLoaded(int playerId, int matchId, long now)
    {
        if (Match?.Id != matchId || Phase != RoomPhase.Loading) return;
        var p = Match.Find(playerId);
        if (p?.Status == PlayStatus.Loading) p.Status = PlayStatus.Loaded;
        else if (!Match.Watchers.Remove(playerId)) return;
        Evaluate(now);
    }

    public void UpdateScore(int playerId, int matchId, Score score, List<HitInfo> hits)
    {
        var p = CurrentEntry(playerId, matchId);
        if (p == null || p.Status != PlayStatus.Playing) return;
        Apply(p, score);
        if (hits == null) return;
        p.NewHits ??= new List<HitInfo>();
        foreach (var h in hits)
            if (h != null && Enum.IsDefined(h.J) && float.IsFinite(h.Ms) && h.F >= 0 && p.NewHits.Count < ProtocolInfo.MaxHitsPerUpdate) p.NewHits.Add(h);
    }

    public void EndPlay(int playerId, int matchId, PlayStatus status, Score score, long now)
    {
        var p = CurrentEntry(playerId, matchId);
        if (p == null || Match.IsDone(p)) return;
        // Avant le départ, la seule issue possible est l'abandon.
        p.Status = Phase == RoomPhase.Playing && status is PlayStatus.Finished or PlayStatus.Failed ? status : PlayStatus.Forfeit;
        Apply(p, score);
        Evaluate(now);
    }

    public void StopMatch(long now)
    {
        if (Match == null) return;
        Match.Stopped = true;
        foreach (var p in Match.Players.Where(p => !Match.IsDone(p))) p.Status = PlayStatus.Forfeit;
        Evaluate(now);
    }

    private PlayerScore CurrentEntry(int playerId, int matchId) => Match?.Id == matchId ? Match.Find(playerId) : null;

    private static void Apply(PlayerScore p, Score s)
    {
        if (s == null) return;
        int best = p.Score.MaxCombo;
        p.Score = Validation.Clean(s);
        p.Score.MaxCombo = Math.Max(p.Score.MaxCombo, best);
    }

    /// <summary>Fait avancer la room si les conditions sont réunies. À appeler après chaque changement et à chaque tick.</summary>
    public void Evaluate(long now)
    {
        switch (Phase)
        {
            case RoomPhase.Lobby:
                if (_forced ? PlayersWithMap.Count == 0 : !EveryoneReady) StopCountdown();
                else if (_startsAt == null)
                {
                    if (ManualStart) break;
                    _startsAt = now + StartCountdownMs;
                    Dirty = true;
                }
                else if (now >= _startsAt) BeginLoading(_forced ? PlayersWithMap : Players, now);
                break;

            case RoomPhase.Loading:
                if (now >= Match.LoadDeadline)
                    foreach (var p in Match.Players.Where(p => p.Status == PlayStatus.Loading)) p.Status = PlayStatus.Forfeit;
                if (Match.Players.TrueForAll(p => p.Status == PlayStatus.Forfeit)) Cancel("No player could load the map.");
                else if (!Match.Players.Exists(p => p.Status == PlayStatus.Loading))
                {
                    Match.WatchersDeadline ??= now + WatchersTimeoutMs;
                    if (Match.Watchers.Count == 0 || now >= Match.WatchersDeadline) Go();
                }
                break;

            case RoomPhase.Playing:
                if (Match.Players.TrueForAll(Match.IsDone)) Finish();
                break;
        }
    }

    private void BeginLoading(List<Member> players, long now)
    {
        NewMatchIfOver(); // la même map peut être rejouée sans être choisie de nouveau
        Match = new Match { Id = _nextMatchId++, Map = Map, Settings = Settings, LoadDeadline = now + LoadTimeoutMs };
        foreach (var m in players)
            Match.Players.Add(new PlayerScore { PlayerId = m.Id, Name = m.Name, Team = Settings.Teams ? m.Team : Team.None, Status = PlayStatus.Loading });
        // Un spectateur sans la map suit la partie sans la charger : rien à attendre de lui.
        Match.Watchers.UnionWith(Members.Where(m => m.IsSpectator && m.MapStatus == MapStatus.Ready).Select(m => m.Id));
        Phase = RoomPhase.Loading;
        ResetReady();
        Broadcast(new MatchLoad { MatchId = Match.Id, Map = Map, Settings = Settings, Players = players.ConvertAll(m => m.Id) });
    }

    private void Go()
    {
        Phase = RoomPhase.Playing;
        Dirty = true;
        foreach (var p in Match.Players.Where(p => p.Status == PlayStatus.Loaded)) p.Status = PlayStatus.Playing;
        foreach (var m in Members)
            m.Session.Send(new MatchGo { MatchId = Match.Id, DelayMs = Math.Max(0, GoDelayMs - m.Session.PingMs / 2) });
    }

    private void Finish()
    {
        BroadcastScores();
        var results = new MatchResults
        {
            MatchId = Match.Id,
            Map = Match.Map,
            Settings = Match.Settings,
            Stopped = Match.Stopped,
            Ranking = Ranking.Rank(Match.Players, Match.Settings.WinCondition)
        };
        if (Match.Settings.Teams) ScoreTeams(results);
        Broadcast(results);
        BackToLobby();
    }

    /// <summary>Désigne l'équipe gagnante de la map et lui donne un point. Ni gagnant ni point si la partie est arrêtée, à égalité, ou si une équipe est vide.</summary>
    private void ScoreTeams(MatchResults results)
    {
        results.RedScore = TeamRules.Score(Match.Players, Team.Red, Match.Settings.WinCondition);
        results.BlueScore = TeamRules.Score(Match.Players, Team.Blue, Match.Settings.WinCondition);
        bool bothPlayed = Match.Players.Exists(p => p.Team == Team.Red) && Match.Players.Exists(p => p.Team == Team.Blue);
        if (bothPlayed && !Match.Stopped && results.RedScore != results.BlueScore)
        {
            results.Winner = results.RedScore > results.BlueScore ? Team.Red : Team.Blue;
            var winner = results.Winner == Team.Red ? Red : Blue;
            winner.Points = Math.Min(winner.Points + 1, Settings.PointsToWin);
            results.IsFinal = winner.Points == Settings.PointsToWin;
        }
        results.RedPoints = Red.Points;
        results.BluePoints = Blue.Points;
        foreach (var r in results.Ranking) r.IsWinner = results.Winner != Team.None && r.Team == results.Winner;
    }

    private void Cancel(string reason)
    {
        Broadcast(new MatchCancelled { MatchId = Match.Id, Reason = reason });
        BackToLobby();
    }

    private void BackToLobby()
    {
        Match = null;
        Phase = RoomPhase.Lobby;
        ResetReady();
    }

    /// <summary>Envoie les scores à tous ceux qui ne sont pas en train de jouer.</summary>
    public void BroadcastScores()
    {
        if (Match == null) return;
        var board = new Scoreboard { MatchId = Match.Id, Scores = Match.Players };
        foreach (var m in Members)
        {
            var entry = Match.Find(m.Id);
            if (Phase == RoomPhase.Loading || entry == null || Match.IsDone(entry)) m.Session.Send(board);
        }
        foreach (var p in Match.Players) p.NewHits = null;
    }

    public void Broadcast(Message message)
    {
        foreach (var m in Members) m.Session.Send(message);
    }

    public RoomInfo Describe(long now) => new()
    {
        Id = Id,
        Name = Name,
        IsPrivate = IsPrivate,
        MaxPlayers = MaxPlayers,
        Phase = Phase,
        Map = Map,
        Settings = Settings,
        Red = Red,
        Blue = Blue,
        StartsInMs = _startsAt == null ? null : (int)Math.Max(0, _startsAt.Value - now),
        ManualStart = ManualStart,
        CanStart = Phase == RoomPhase.Lobby && EveryoneReady,
        CanForceStart = Phase == RoomPhase.Lobby && PlayersWithMap.Count > 0,
        Members = Members.ConvertAll(m => new MemberInfo
        {
            Id = m.Id,
            Name = m.Name,
            IsHost = m == Host,
            IsSpectator = m.IsSpectator,
            IsTournament = m.IsTournament,
            Team = m.Team,
            IsReady = IsReady(m),
            MapStatus = m.MapStatus,
            MapProgress = m.MapProgress,
            PingMs = m.Session.PingMs
        })
    };

    public RoomSummary Summarize() => new()
    {
        Id = Id,
        Name = Name,
        IsPrivate = IsPrivate,
        HostName = Host?.Name,
        Players = PlayerCount,
        MaxPlayers = MaxPlayers,
        Phase = Phase,
        MapTitle = Map?.Title,
        WinCondition = Settings.WinCondition
    };
}
