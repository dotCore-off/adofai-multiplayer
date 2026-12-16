using System.Collections.Generic;

namespace TournoiDelom.Protocol
{
    public abstract class Message { }

    // ---- Client -> server ----

    public sealed class Hello : Message
    {
        public int Protocol;
        public string Name;
        /// <summary>The client can send StartMatch. False before 1.11.0: the rooms it hosts start by themselves.</summary>
        public bool StartsManually;
        /// <summary>The client understands Accounts: without a name or a ticket, the server answers with it. False before 1.14.0.</summary>
        public bool KnowsAccounts;
        /// <summary>Proof that the player owns the game, for a server with Steam accounts.</summary>
        public byte[] SteamTicket;
    }
    public sealed class Pong : Message { public long Stamp; }
    public sealed class ListRooms : Message { }
    public sealed class CreateRoom : Message
    {
        public string Name;
        public bool IsPrivate;
        public string Password;
        public int MaxPlayers;
        public RoomSettings Settings;
    }
    public sealed class JoinRoom : Message
    {
        public string RoomId;
        public string Password;
        /// <summary>Joins as a display client, outside the player count.</summary>
        public bool Tournament;
    }
    public sealed class LeaveRoom : Message { }
    /// <summary>Host only.</summary>
    public sealed class SetMap : Message { public MapInfo Map; }
    /// <summary>Host only: the server draws a map among these titles (2 to 20).</summary>
    public sealed class SpinRoulette : Message { public List<string> Titles; }
    /// <summary>Host only.</summary>
    public sealed class SetSettings : Message { public RoomSettings Settings; }
    /// <summary>Host only to become a spectator. A former host who was watching can always play again.</summary>
    public sealed class SetSpectator : Message { public bool Spectator; }
    /// <summary>Players choose their own team; the host can move anyone.</summary>
    public sealed class SetTeam : Message { public int PlayerId; public Team Team; }
    /// <summary>Host only: name and points of a team.</summary>
    public sealed class SetTeamInfo : Message { public Team Team; public string Name; public int Points; }
    /// <summary>Host only.</summary>
    public sealed class KickPlayer : Message { public int PlayerId; }
    /// <summary>Host only: hands over to another member, except a tournament client.</summary>
    public sealed class SetHost : Message { public int PlayerId; }
    /// <summary>
    /// Host only, and only if RoomInfo.ManualStart is true: starts the countdown, or stops it with Cancel. With Force, the match waits for no one and
    /// is played by those who have the map.
    /// </summary>
    public sealed class StartMatch : Message { public bool Force; public bool Cancel; }
    /// <summary>Host only: ends the running match; those still playing are forfeited.</summary>
    public sealed class StopMatch : Message { }
    public sealed class SendChat : Message { public string Text; }
    /// <summary>Spectators only: emote to play on a player's screen.</summary>
    public sealed class SendEmote : Message { public int PlayerId; public Emote Emote; }
    public sealed class SetReady : Message { public bool Ready; }
    public sealed class ReportMap : Message { public string MapKey; public MapStatus Status; public float Progress; }
    /// <summary>The level is loaded and waits for the start.</summary>
    public sealed class LevelLoaded : Message { public int MatchId; }
    public sealed class ScoreUpdate : Message { public int MatchId; public Score Score; public List<HitInfo> Hits; }
    public sealed class PlayEnded : Message { public int MatchId; public PlayStatus Status; public Score Score; }

    // ---- Server -> client ----

    public sealed class Welcome : Message
    {
        public int PlayerId;
        public string Name;
        /// <summary>The server knows SetHost. False before 1.9.0, where receiving it would close the connection.</summary>
        public bool CanSetHost;
    }
    /// <summary>Answer to a Hello that lacks what the server wants: a Steam ticket, or otherwise a name. A new Hello is expected.</summary>
    public sealed class Accounts : Message { public bool Steam; }
    public sealed class Ping : Message { public long Stamp; }
    public sealed class ServerError : Message { public string Text; public bool Fatal; }
    public sealed class RoomList : Message { public List<RoomSummary> Rooms; }
    public sealed class RoomState : Message { public RoomInfo Room; }
    /// <summary>PlayerId is 0, without a Name, for a server message (arrival, departure…).</summary>
    public sealed class ChatMessage : Message { public int PlayerId; public string Name; public string Text; }
    /// <summary>PlayerId is the target.</summary>
    public sealed class EmoteMessage : Message { public int PlayerId; public Emote Emote; }
    /// <summary>Winner is the index of the drawn map. The host puts it in the room once the animation is over.</summary>
    public sealed class Roulette : Message { public List<string> Titles; public int Winner; }
    public sealed class LeftRoom : Message { public string Reason; }
    public sealed class MatchLoad : Message
    {
        public int MatchId;
        public MapInfo Map;
        public RoomSettings Settings;
        public List<int> Players;
    }
    /// <summary>Synchronized start: the delay is already corrected for each player's latency.</summary>
    public sealed class MatchGo : Message { public int MatchId; public int DelayMs; }
    public sealed class Scoreboard : Message { public int MatchId; public List<PlayerScore> Scores; }
    public sealed class MatchResults : Message
    {
        public int MatchId;
        public MapInfo Map;
        public RoomSettings Settings;
        public List<RankedScore> Ranking;
        /// <summary>Team scores on this map (zero without teams).</summary>
        public double RedScore;
        public double BlueScore;
        /// <summary>Winning team, None without teams or on a tie.</summary>
        public Team Winner;
        /// <summary>The winning team wins the whole match, not just the map.</summary>
        public bool IsFinal;
        /// <summary>Team points after this map.</summary>
        public int RedPoints;
        public int BluePoints;
        /// <summary>The host stopped the match early: no team scores.</summary>
        public bool Stopped;
    }
    /// <summary>The match is cancelled without results (no one could load the map).</summary>
    public sealed class MatchCancelled : Message { public int MatchId; public string Reason; }
}
