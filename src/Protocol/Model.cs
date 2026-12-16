using System;
using System.Collections.Generic;
using System.Linq;

namespace TournoiDelom.Protocol
{
    public static class ProtocolInfo
    {
        /// <summary>
        /// To increment when an existing message changes: client and server must have the same value. A mere addition is announced in Welcome
        /// instead.
        /// </summary>
        public const int Version = 6;
        public const int DefaultPort = 27500;
        public const int MaxFrameBytes = 64 * 1024;

        public const int NameMinLength = 2;
        public const int NameMaxLength = 20;
        public const int RoomNameMaxLength = 32;
        public const int PasswordMaxLength = 64;
        public const int MinPlayers = 2;
        public const int MaxPlayers = 16;
        /// <summary>Tournament clients per room, on top of the players.</summary>
        public const int MaxTournamentClients = 4;
        public const int TeamNameMaxLength = 20;
        public const int MaxBestOf = 13;
        public const int MaxHitsPerUpdate = 64;
        public const int ChatMaxLength = 200;
        public const int MaxRouletteMaps = 20;
        /// <summary>Length of the draw, the same for everyone: the map is only put in the room at the end.</summary>
        public const int RouletteMs = 12000;

        public const float MinSpeed = 0.5f;
        public const float MaxSpeed = 2f;
    }

    public enum WinCondition { MaxCombo, Accuracy, XAccuracy }

    public enum Team { None, Red, Blue }

    /// <summary>Taunts sent by spectators, in the order of the keys 1 to 0, then V. New ones go at the end: older versions ignore them.</summary>
    public enum Emote { Clown, Skull, Laugh, Turtle, Chicken, Tomato, Salt, Trash, Clap, Yawn, Vomit }

    public enum RoomPhase { Lobby, Loading, Playing }

    /// <summary>Same values as the Difficulty enum of the game.</summary>
    public enum JudgeDifficulty { Lenient, Normal, Strict }

    /// <summary>Same values as the HitMarginLimit enum of the game.</summary>
    public enum JudgeLimit { None, PerfectsOnly, PurePerfectOnly }

    /// <summary>Same values as the HoldBehavior enum of the game.</summary>
    public enum HoldRule { Normal, CanHitEnd, NoHoldNeeded }

    public enum MapKind { Official, Custom }

    /// <summary>State of the map of the room for a given player.</summary>
    public enum MapStatus { Unknown, Checking, Missing, Downloading, DifferentVersion, Ready }

    public enum PlayStatus { Loading, Loaded, Playing, Finished, Failed, Forfeit }

    public enum Judgement
    {
        TooEarly, VeryEarly, EarlyPerfect, PerfectMinus, XPerfect, PerfectPlus,
        LatePerfect, VeryLate, TooLate, Miss, Overload
    }

    public sealed class MapInfo
    {
        public MapKind Kind;
        /// <summary>"1-X" for an official level, folder name for a custom map.</summary>
        public string Id;
        public string Title;
        public string Artist;
        public string Author;
        /// <summary>0 if the map doesn't come from the Workshop.</summary>
        public ulong WorkshopId;
        /// <summary>SHA-256 of the .adofai file: ensures that everyone plays the same version.</summary>
        public string Hash;

        public string Key => Kind + ":" + Id + ":" + Hash;
    }

    public sealed class RoomSettings
    {
        public WinCondition WinCondition = WinCondition.XAccuracy;
        public bool NoFail = true;
        public float Speed = 1f;
        public JudgeDifficulty Difficulty = JudgeDifficulty.Normal;
        public JudgeLimit Limit = JudgeLimit.None;
        public HoldRule Holds = HoldRule.Normal;
        /// <summary>Two teams compete, and each map won gives a point.</summary>
        public bool Teams;
        /// <summary>Odd number of maps: the first team to win more than half of them wins the match.</summary>
        public int BestOf = 5;

        [Newtonsoft.Json.JsonIgnore]
        public int PointsToWin => BestOf / 2 + 1;

        public RoomSettings Clone() => (RoomSettings)MemberwiseClone();
    }

    public sealed class RoomSummary
    {
        public string Id;
        public string Name;
        public bool IsPrivate;
        public string HostName;
        public int Players;
        public int MaxPlayers;
        public RoomPhase Phase;
        public string MapTitle;
        public WinCondition WinCondition;
    }

    public sealed class MemberInfo
    {
        public int Id;
        public string Name;
        public bool IsHost;
        public bool IsSpectator;
        /// <summary>Display client: always a spectator, outside the player count, never host.</summary>
        public bool IsTournament;
        public Team Team;
        public bool IsReady;
        public MapStatus MapStatus;
        /// <summary>0..1, meaningful during a download.</summary>
        public float MapProgress;
        public int PingMs;
    }

    public sealed class TeamInfo
    {
        public string Name;
        public int Points;
    }

    public sealed class RoomInfo
    {
        public string Id;
        public string Name;
        public bool IsPrivate;
        public int MaxPlayers;
        public RoomPhase Phase;
        public MapInfo Map;
        public RoomSettings Settings;
        public List<MemberInfo> Members = new List<MemberInfo>();
        public TeamInfo Red = new TeamInfo();
        public TeamInfo Blue = new TeamInfo();
        /// <summary>Time before the start, or null without a countdown.</summary>
        public int? StartsInMs;
        /// <summary>
        /// The host starts the match with StartMatch. False if the server or the host's mod is older: it then starts as soon as everyone is ready.
        /// </summary>
        public bool ManualStart;
        /// <summary>Everyone is ready. The host is as soon as they have the map, since they start the match.</summary>
        public bool CanStart;
        /// <summary>At least one player has the map.</summary>
        public bool CanForceStart;
    }

    /// <summary>A hit: judgement and offset in milliseconds (negative = early).</summary>
    public sealed class HitInfo
    {
        public Judgement J;
        public float Ms;
        /// <summary>Tile the planet was on (seqID of the game).</summary>
        public int F;
        /// <summary>The hit moved the planet. False for a rejected press (too early, overload…).</summary>
        public bool L;
    }

    public sealed class Score
    {
        public float Progress;
        /// <summary>"Classic" accuracy of the game: 1 = 100%, and can go slightly above.</summary>
        public float Accuracy;
        public float XAccuracy;
        public int Combo;
        public int MaxCombo;
        /// <summary>Number of hits per judgement, indexed by <see cref="Judgement"/>.</summary>
        public int[] Counts = new int[JudgementRules.Count];
    }

    public sealed class PlayerScore
    {
        public int PlayerId;
        public string Name;
        public Team Team;
        public PlayStatus Status;
        public Score Score = new Score();
        /// <summary>Hits received since the last broadcast (spectators only).</summary>
        public List<HitInfo> NewHits;
    }

    public sealed class RankedScore
    {
        public int Rank;
        public bool IsWinner;
        public int PlayerId;
        public string Name;
        public Team Team;
        public PlayStatus Status;
        public Score Score;
    }

    public static class TeamRules
    {
        /// <summary>
        /// Score of a team: sum of max combos, or average accuracy. A forfeit counts as zero, and the accuracy of an eliminated player is multiplied
        /// by the share of the map they played.
        /// </summary>
        public static double Score(IEnumerable<PlayerScore> players, Team team, WinCondition condition)
        {
            var values = players.Where(p => p.Team == team).Select(p => Value(p, condition)).ToList();
            if (values.Count == 0) return 0;
            return Math.Round(condition == WinCondition.MaxCombo ? values.Sum() : values.Average(), 6);
        }

        private static double Value(PlayerScore p, WinCondition condition)
        {
            if (p.Status == PlayStatus.Forfeit) return 0;
            if (condition == WinCondition.MaxCombo) return p.Score.MaxCombo;
            double value = condition == WinCondition.Accuracy ? p.Score.Accuracy : p.Score.XAccuracy;
            return p.Status == PlayStatus.Failed ? value * p.Score.Progress : value;
        }
    }

    public static class JudgementRules
    {
        public const int Count = (int)Judgement.Overload + 1;

        /// <summary>The combo only grows on a Perfect (X, + or -); any other hit resets it.</summary>
        public static bool KeepsCombo(Judgement j) =>
            j == Judgement.XPerfect || j == Judgement.PerfectMinus || j == Judgement.PerfectPlus;
    }
}
