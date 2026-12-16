using System.Security.Cryptography;
using TournoiDelom.Protocol;

namespace TournoiDelom.Server;

/// <summary>Network side of a client: a socket, or a fake client in the tests.</summary>
public interface IPeer
{
    void Send(Message message);
    void Close();
}

public sealed class Session(int id, IPeer peer, long now)
{
    public int Id { get; } = id;
    public string Name;
    public Room Room;
    public int PingMs;
    public long ConnectedAt = now;
    public long LastSeen = now;
    public long NextJoinAllowed;
    /// <summary>Moves one second per chat message: too far ahead of the clock means spam.</summary>
    public long ChatClock;
    /// <summary>Same idea for emotes.</summary>
    public long EmoteClock;
    /// <summary>Its mod has the button that starts the match.</summary>
    public bool StartsManually;

    public void Send(Message message) => peer.Send(message);
    public void Close() => peer.Close();
}

/// <summary>All the logic of the server, without a network or a clock of its own. Not thread-safe: the caller must use a single thread.</summary>
/// <param name="steam">Only lets in players who own the game, or null to let anyone choose a name.</param>
public sealed class Hub(int maxRooms = 200, SteamTickets steam = null)
{
    private const string RoomIdAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int HelloTimeoutMs = 10_000;
    private const int SilenceTimeoutMs = 20_000;
    private const int PingIntervalMs = 3_000;
    private const int WrongPasswordDelayMs = 1_500;
    private const int ChatIntervalMs = 1_000;
    private const int ChatBurst = 5;
    private const int EmoteIntervalMs = 500;
    private const int EmoteBurst = 6;

    private readonly Dictionary<int, Session> _sessions = new();
    private readonly Dictionary<string, Room> _rooms = new();
    private int _nextSessionId = 1;
    private long _nextPing;

    public int SessionCount => _sessions.Count;
    public int RoomCount => _rooms.Count;

    public int Connect(IPeer peer, long now)
    {
        var session = new Session(_nextSessionId++, peer, now);
        _sessions.Add(session.Id, session);
        return session.Id;
    }

    public void Disconnect(int sessionId, long now)
    {
        if (!_sessions.Remove(sessionId, out var session)) return;
        Leave(session, now);
        FlushRooms(now);
    }

    public void Receive(int sessionId, Message message, long now)
    {
        if (!_sessions.TryGetValue(sessionId, out var session)) return;
        session.LastSeen = now;

        if (session.Name == null)
        {
            if (message is Hello hello) OnHello(session, hello);
            else Reject(session, "Connection refused: identification expected.");
            return;
        }

        string error = Handle(session, message, now);
        if (error != null) session.Send(new ServerError { Text = error });
        FlushRooms(now);
    }

    /// <summary>To call about 10 times per second.</summary>
    public void Tick(long now)
    {
        foreach (var s in _sessions.Values.ToList())
        {
            bool dead = s.Name == null ? now - s.ConnectedAt > HelloTimeoutMs : now - s.LastSeen > SilenceTimeoutMs;
            if (!dead) continue;
            s.Close();
            Disconnect(s.Id, now);
        }

        if (now >= _nextPing)
        {
            _nextPing = now + PingIntervalMs;
            foreach (var s in _sessions.Values.Where(s => s.Name != null)) s.Send(new Ping { Stamp = now });
            foreach (var r in _rooms.Values) r.Dirty = true; // refreshes the displayed pings
        }

        foreach (var room in _rooms.Values)
        {
            room.Evaluate(now);
            room.BroadcastScores();
        }
        FlushRooms(now);
    }

    private void OnHello(Session session, Hello hello)
    {
        if (hello.Protocol != ProtocolInfo.Version)
        {
            Reject(session, $"Version mismatch: the server uses protocol {ProtocolInfo.Version}, your mod uses {hello.Protocol}. Update the older one.");
            return;
        }
        string name = Validation.Text(hello.Name, ProtocolInfo.NameMaxLength);
        if (steam != null)
        {
            if (hello.SteamTicket == null)
            {
                if (hello.KnowsAccounts) session.Send(new Accounts { Steam = true });
                else Reject(session, "This server uses Steam accounts: update the mod to join.");
                return;
            }
            if (!steam.ProvesOwnership(hello.SteamTicket, DateTimeOffset.UtcNow))
            {
                Reject(session, "Steam doesn't confirm that you own the game. Restart Steam, then try again.");
                return;
            }
            if (name.Length < ProtocolInfo.NameMinLength) name = "Player"; // Steam accepts names that the cleanup empties
        }
        else if (name.Length < ProtocolInfo.NameMinLength)
        {
            if (hello.KnowsAccounts && string.IsNullOrEmpty(hello.Name))
            {
                session.Send(new Accounts());
                return;
            }
            Reject(session, $"Your name must be {ProtocolInfo.NameMinLength} to {ProtocolInfo.NameMaxLength} characters long.");
            return;
        }
        session.Name = name;
        session.StartsManually = hello.StartsManually;
        session.Send(new Welcome { PlayerId = session.Id, Name = name, CanSetHost = true });
    }

    private static void Reject(Session session, string text)
    {
        session.Send(new ServerError { Text = text, Fatal = true });
        session.Close();
    }

    private string Handle(Session session, Message message, long now)
    {
        switch (message)
        {
            case Pong m:
                session.PingMs = (int)Math.Clamp(now - m.Stamp, 0, 2000);
                return null;
            case ListRooms:
                session.Send(new RoomList { Rooms = _rooms.Values.Select(r => r.Summarize()).ToList() });
                return null;
            case CreateRoom m: return OnCreate(session, m, now);
            case JoinRoom m: return OnJoin(session, m, now);
        }

        var room = session.Room;
        if (room == null) return "You are not in a room.";
        var member = room.Find(session.Id);

        switch (message)
        {
            case LeaveRoom:
                Leave(session, now);
                session.Send(new LeftRoom());
                return null;
            case SetReady m: return room.SetReady(member, m.Ready, now);
            case SetTeam m: return room.SetTeam(member, m.PlayerId, m.Team);
            case SetSpectator m when !m.Spectator: return room.SetSpectator(member, false, now);
            case SendChat m: return OnChat(session, room, member, m, now);
            case SendEmote m: return OnEmote(session, room, member, m, now);
            case ReportMap m when Enum.IsDefined(m.Status):
                room.ReportMap(member, m.MapKey, m.Status, float.IsFinite(m.Progress) ? Math.Clamp(m.Progress, 0, 1) : 0, now);
                return null;
            case LevelLoaded m:
                room.LevelLoaded(session.Id, m.MatchId, now);
                return null;
            case ScoreUpdate m:
                room.UpdateScore(session.Id, m.MatchId, m.Score, m.Hits);
                return null;
            case PlayEnded m:
                room.EndPlay(session.Id, m.MatchId, m.Status, m.Score, now);
                return null;
        }

        if (member != room.Host) return "Only the host can do that.";
        switch (message)
        {
            case SetMap m:
                var map = Validation.Clean(m.Map);
                return map == null ? "Invalid map." : room.SetMap(map);
            case SpinRoulette m:
                if (m.Titles == null || m.Titles.Count is < 2 or > ProtocolInfo.MaxRouletteMaps) return "Invalid roulette.";
                return room.SpinRoulette(m.Titles.ConvertAll(t => Validation.Text(t, 100) is { Length: > 0 } title ? title : "?"), now);
            case SetSettings m: return room.SetSettings(Validation.Clean(m.Settings));
            case SetSpectator: return room.SetSpectator(member, true, now);
            case SetHost m: return room.SetHost(m.PlayerId);
            case SetTeamInfo m: return room.SetTeamInfo(m.Team, m.Name, m.Points);
            case StartMatch m: return room.Start(m.Force, m.Cancel, now);
            case StopMatch:
                room.StopMatch(now);
                return null;
            case KickPlayer m:
                var target = room.Find(m.PlayerId);
                if (target == null || target == member) return "Player not found.";
                room.Kick(m.PlayerId, now);
                target.Session.Room = null;
                target.Session.Send(new LeftRoom { Reason = "The host kicked you from the room." });
                return null;
            default: return "Unexpected message.";
        }
    }

    private string OnCreate(Session session, CreateRoom m, long now)
    {
        if (_rooms.Count >= maxRooms) return "The server is full, try again later.";
        string password = null;
        if (m.IsPrivate)
        {
            password = m.Password ?? "";
            if (password.Length is 0 or > ProtocolInfo.PasswordMaxLength) return "A private room needs a password.";
        }
        Leave(session, now);

        string name = Validation.Text(m.Name, ProtocolInfo.RoomNameMaxLength);
        if (name.Length == 0) name = session.Name + "'s room";
        int maxPlayers = Math.Clamp(m.MaxPlayers, ProtocolInfo.MinPlayers, ProtocolInfo.MaxPlayers);
        var room = new Room(NewRoomId(), name, maxPlayers, password, Validation.Clean(m.Settings));
        _rooms.Add(room.Id, room);
        room.Add(session);
        session.Room = room;
        return null;
    }

    private string OnJoin(Session session, JoinRoom m, long now)
    {
        if (!_rooms.TryGetValue((m.RoomId ?? "").Trim().ToUpperInvariant(), out var room)) return "This room no longer exists.";
        if (room == session.Room) return null;
        if (room.WasKicked(session.Id)) return "You were kicked from this room.";
        if (m.Tournament)
        {
            if (room.Members.Count(x => x.IsTournament) >= ProtocolInfo.MaxTournamentClients) return "This room already has enough tournament clients.";
        }
        else if (room.PlayerCount >= room.MaxPlayers) return "This room is full.";
        if (now < session.NextJoinAllowed) return "Wait a moment before trying again.";
        if (!room.CheckPassword(m.Password))
        {
            session.NextJoinAllowed = now + WrongPasswordDelayMs;
            return "Wrong password.";
        }
        Leave(session, now);
        room.Add(session, m.Tournament);
        session.Room = room;
        return null;
    }

    private static string OnChat(Session session, Room room, Member member, SendChat m, long now)
    {
        string text = Validation.Text(m.Text, ProtocolInfo.ChatMaxLength, keepBrackets: true); // "<3" is allowed: the client interprets no tags
        if (text.Length == 0) return null;
        long clock = Math.Max(now, session.ChatClock) + ChatIntervalMs;
        if (clock > now + ChatBurst * ChatIntervalMs) return "You are sending messages too fast.";
        session.ChatClock = clock;
        if (Roll.TryParse(text, out int min, out int max, out string error))
        {
            if (error != null) return error;
            room.Broadcast(new ChatMessage { Text = Roll.Result(member.Name, RandomNumberGenerator.GetInt32(min, max + 1), min, max) });
            return null;
        }
        room.Broadcast(new ChatMessage { PlayerId = member.Id, Name = member.Name, Text = text });
        return null;
    }

    private static string OnEmote(Session session, Room room, Member member, SendEmote m, long now)
    {
        if (!member.IsSpectator) return "Only spectators can send emotes.";
        // The player may have left while the spectator was clicking: no need to report it.
        if (!Enum.IsDefined(m.Emote) || room.Find(m.PlayerId) is not { IsSpectator: false }) return null;
        long clock = Math.Max(now, session.EmoteClock) + EmoteIntervalMs;
        if (clock > now + EmoteBurst * EmoteIntervalMs) return null;
        session.EmoteClock = clock;
        room.Broadcast(new EmoteMessage { PlayerId = m.PlayerId, Emote = m.Emote });
        return null;
    }

    private void Leave(Session session, long now)
    {
        var room = session.Room;
        if (room == null) return;
        session.Room = null;
        room.Remove(session.Id, now);
        if (room.Members.Count == 0) _rooms.Remove(room.Id);
    }

    private string NewRoomId()
    {
        string id;
        do id = RandomNumberGenerator.GetString(RoomIdAlphabet, 5);
        while (_rooms.ContainsKey(id));
        return id;
    }

    private void FlushRooms(long now)
    {
        foreach (var room in _rooms.Values.Where(r => r.Dirty))
        {
            room.Dirty = false;
            room.Broadcast(new RoomState { Room = room.Describe(now) });
        }
    }
}
