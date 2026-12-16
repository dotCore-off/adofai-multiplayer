using System;
using System.Collections.Generic;
using System.Linq;

namespace TournoiDelom.Protocol
{
    public static class ProtocolInfo
    {
        /// <summary>À incrémenter dès qu'un message existant change : client et serveur doivent avoir la même valeur. Un simple ajout s'annonce plutôt dans Welcome.</summary>
        public const int Version = 6;
        public const int DefaultPort = 27500;
        public const int MaxFrameBytes = 64 * 1024;

        public const int NameMinLength = 2;
        public const int NameMaxLength = 20;
        public const int RoomNameMaxLength = 32;
        public const int PasswordMaxLength = 64;
        public const int MinPlayers = 2;
        public const int MaxPlayers = 16;
        /// <summary>Clients tournoi par room, en plus des joueurs.</summary>
        public const int MaxTournamentClients = 4;
        public const int TeamNameMaxLength = 20;
        public const int MaxBestOf = 13;
        public const int MaxHitsPerUpdate = 64;
        public const int ChatMaxLength = 200;
        public const int MaxRouletteMaps = 20;
        /// <summary>Durée du tirage, la même chez tout le monde : la map n'est mise dans la room qu'à la fin.</summary>
        public const int RouletteMs = 12000;

        public const float MinSpeed = 0.5f;
        public const float MaxSpeed = 2f;
    }

    /// <summary>Critère de victoire choisi à la création de la room.</summary>
    public enum WinCondition { MaxCombo, Accuracy, XAccuracy }

    public enum Team { None, Red, Blue }

    /// <summary>Moqueries envoyées par les spectateurs. L'ordre est celui des touches 1 à 0, puis V. Une nouvelle s'ajoute à la fin : les anciennes versions l'ignorent.</summary>
    public enum Emote { Clown, Skull, Laugh, Turtle, Chicken, Tomato, Salt, Trash, Clap, Yawn, Vomit }

    public enum RoomPhase { Lobby, Loading, Playing }

    /// <summary>Mêmes valeurs que l'enum Difficulty du jeu.</summary>
    public enum JudgeDifficulty { Lenient, Normal, Strict }

    /// <summary>Mêmes valeurs que l'enum HitMarginLimit du jeu.</summary>
    public enum JudgeLimit { None, PerfectsOnly, PurePerfectOnly }

    /// <summary>Mêmes valeurs que l'enum HoldBehavior du jeu.</summary>
    public enum HoldRule { Normal, CanHitEnd, NoHoldNeeded }

    public enum MapKind { Official, Custom }

    /// <summary>État de la map de la room chez un joueur donné.</summary>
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
        /// <summary>« 1-X » pour un niveau officiel, nom du dossier pour une map custom.</summary>
        public string Id;
        public string Title;
        public string Artist;
        public string Author;
        /// <summary>0 si la map ne vient pas du Workshop.</summary>
        public ulong WorkshopId;
        /// <summary>SHA-256 du fichier .adofai : garantit que tout le monde joue la même version.</summary>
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
        /// <summary>Deux équipes s'affrontent, une map gagnée rapporte un point.</summary>
        public bool Teams;
        /// <summary>Nombre impair de maps : la première équipe à en gagner plus de la moitié remporte la rencontre.</summary>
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
        /// <summary>Client d'affichage : spectateur permanent, hors effectif, jamais host.</summary>
        public bool IsTournament;
        public Team Team;
        public bool IsReady;
        public MapStatus MapStatus;
        /// <summary>0..1, pertinent pendant un téléchargement.</summary>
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
        /// <summary>Délai avant lancement, ou null hors compte à rebours.</summary>
        public int? StartsInMs;
        /// <summary>L'host lance la partie avec StartMatch. Faux si le serveur ou le mod de l'host est plus ancien : elle démarre alors dès que tout le monde est prêt.</summary>
        public bool ManualStart;
        /// <summary>Tout le monde est prêt. L'host l'est dès qu'il a la map : c'est lui qui lance.</summary>
        public bool CanStart;
        /// <summary>Au moins un joueur a la map.</summary>
        public bool CanForceStart;
    }

    /// <summary>Une frappe : jugement et écart en millisecondes (négatif = en avance).</summary>
    public sealed class HitInfo
    {
        public Judgement J;
        public float Ms;
        /// <summary>Tuile sur laquelle était la planète au moment de la frappe (seqID du jeu).</summary>
        public int F;
        /// <summary>La frappe a fait avancer la planète. Faux pour un appui refusé (trop tôt, surcharge...).</summary>
        public bool L;
    }

    public sealed class Score
    {
        public float Progress;
        /// <summary>Précision « classique » du jeu : 1 = 100 %, peut légèrement dépasser 1.</summary>
        public float Accuracy;
        public float XAccuracy;
        public int Combo;
        public int MaxCombo;
        /// <summary>Nombre de frappes par jugement, indexé par <see cref="Judgement"/>.</summary>
        public int[] Counts = new int[JudgementRules.Count];
    }

    public sealed class PlayerScore
    {
        public int PlayerId;
        public string Name;
        public Team Team;
        public PlayStatus Status;
        public Score Score = new Score();
        /// <summary>Frappes reçues depuis la dernière diffusion (spectateurs uniquement).</summary>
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
        /// Score d'une équipe : somme des combos max, ou moyenne des précisions. Un forfait compte zéro, et la précision
        /// d'un joueur éliminé est multipliée par la part de la map qu'il a jouée.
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

        /// <summary>Le combo n'avance que sur un Perfect (X, + ou -) ; toute autre frappe le remet à zéro.</summary>
        public static bool KeepsCombo(Judgement j) =>
            j == Judgement.XPerfect || j == Judgement.PerfectMinus || j == Judgement.PerfectPlus;
    }
}
