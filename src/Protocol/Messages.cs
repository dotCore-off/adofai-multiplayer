using System.Collections.Generic;

namespace TournoiDelom.Protocol
{
    public abstract class Message { }

    // ---- Client -> serveur ----

    public sealed class Hello : Message
    {
        public int Protocol;
        public string Name;
        /// <summary>Le client sait envoyer StartMatch. Faux avant la 1.11.0 : les rooms dont il est l'host démarrent toutes seules.</summary>
        public bool StartsManually;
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
        /// <summary>Rejoint comme client d'affichage, hors effectif.</summary>
        public bool Tournament;
    }
    public sealed class LeaveRoom : Message { }
    /// <summary>Host uniquement.</summary>
    public sealed class SetMap : Message { public MapInfo Map; }
    /// <summary>Host uniquement : le serveur tire une map parmi ces titres (de 2 à 20).</summary>
    public sealed class SpinRoulette : Message { public List<string> Titles; }
    /// <summary>Host uniquement.</summary>
    public sealed class SetSettings : Message { public RoomSettings Settings; }
    /// <summary>Host uniquement pour devenir spectateur. Un ancien host qui regardait peut toujours revenir jouer.</summary>
    public sealed class SetSpectator : Message { public bool Spectator; }
    /// <summary>Chacun choisit son équipe ; l'host peut déplacer tout le monde.</summary>
    public sealed class SetTeam : Message { public int PlayerId; public Team Team; }
    /// <summary>Host uniquement : nom et points d'une équipe.</summary>
    public sealed class SetTeamInfo : Message { public Team Team; public string Name; public int Points; }
    /// <summary>Host uniquement.</summary>
    public sealed class KickPlayer : Message { public int PlayerId; }
    /// <summary>Host uniquement : cède sa place à un autre membre, sauf un client tournoi.</summary>
    public sealed class SetHost : Message { public int PlayerId; }
    /// <summary>
    /// Host uniquement, et seulement si RoomInfo.ManualStart est vrai : lance le compte à rebours, ou l'arrête avec Cancel.
    /// Avec Force, la partie se joue sans attendre personne, entre les joueurs qui ont la map.
    /// </summary>
    public sealed class StartMatch : Message { public bool Force; public bool Cancel; }
    /// <summary>Host uniquement : termine la partie en cours ; ceux qui jouent encore sont déclarés forfait.</summary>
    public sealed class StopMatch : Message { }
    public sealed class SendChat : Message { public string Text; }
    /// <summary>Spectateurs uniquement : emote à jouer sur l'écran d'un joueur.</summary>
    public sealed class SendEmote : Message { public int PlayerId; public Emote Emote; }
    public sealed class SetReady : Message { public bool Ready; }
    public sealed class ReportMap : Message { public string MapKey; public MapStatus Status; public float Progress; }
    /// <summary>Le niveau est chargé et attend le départ.</summary>
    public sealed class LevelLoaded : Message { public int MatchId; }
    public sealed class ScoreUpdate : Message { public int MatchId; public Score Score; public List<HitInfo> Hits; }
    public sealed class PlayEnded : Message { public int MatchId; public PlayStatus Status; public Score Score; }

    // ---- Serveur -> client ----

    public sealed class Welcome : Message
    {
        public int PlayerId;
        public string Name;
        /// <summary>Le serveur connaît SetHost. Faux avant la 1.9.0 : il couperait la connexion en le recevant.</summary>
        public bool CanSetHost;
    }
    public sealed class Ping : Message { public long Stamp; }
    public sealed class ServerError : Message { public string Text; public bool Fatal; }
    public sealed class RoomList : Message { public List<RoomSummary> Rooms; }
    public sealed class RoomState : Message { public RoomInfo Room; }
    /// <summary>PlayerId vaut 0 pour une annonce du serveur (arrivée, départ...), alors sans Name.</summary>
    public sealed class ChatMessage : Message { public int PlayerId; public string Name; public string Text; }
    /// <summary>PlayerId est le joueur visé.</summary>
    public sealed class EmoteMessage : Message { public int PlayerId; public Emote Emote; }
    /// <summary>Winner est l'index de la map tirée. L'host la met dans la room une fois l'animation finie.</summary>
    public sealed class Roulette : Message { public List<string> Titles; public int Winner; }
    public sealed class LeftRoom : Message { public string Reason; }
    public sealed class MatchLoad : Message
    {
        public int MatchId;
        public MapInfo Map;
        public RoomSettings Settings;
        public List<int> Players;
    }
    /// <summary>Départ synchronisé : le délai est déjà corrigé de la latence de chaque joueur.</summary>
    public sealed class MatchGo : Message { public int MatchId; public int DelayMs; }
    public sealed class Scoreboard : Message { public int MatchId; public List<PlayerScore> Scores; }
    public sealed class MatchResults : Message
    {
        public int MatchId;
        public MapInfo Map;
        public RoomSettings Settings;
        public List<RankedScore> Ranking;
        /// <summary>Score des équipes sur cette map (zéro sans équipes).</summary>
        public double RedScore;
        public double BlueScore;
        /// <summary>Équipe gagnante, None sans équipes ou en cas d'égalité.</summary>
        public Team Winner;
        /// <summary>L'équipe gagnante remporte la rencontre, pas seulement la map.</summary>
        public bool IsFinal;
        /// <summary>Points des équipes après cette map.</summary>
        public int RedPoints;
        public int BluePoints;
        /// <summary>L'host a arrêté la partie avant la fin : aucune équipe ne marque.</summary>
        public bool Stopped;
    }
    /// <summary>La partie est annulée sans résultat (personne n'a pu charger la map).</summary>
    public sealed class MatchCancelled : Message { public int MatchId; public string Reason; }
}
