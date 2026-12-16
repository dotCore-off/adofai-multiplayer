using System;
using System.Collections.Generic;
using System.Linq;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.Net
{
    /// <summary>Score en direct d'un joueur, avec ses dernières frappes.</summary>
    public sealed class LiveScore
    {
        public const int MaxRecentHits = 48;
        public PlayerScore Player;
        public readonly List<HitInfo> Recent = new List<HitInfo>();

        public void Apply(PlayerScore score)
        {
            Player = score;
            if (score.NewHits == null) return;
            Recent.AddRange(score.NewHits);
            if (Recent.Count > MaxRecentHits) Recent.RemoveRange(0, Recent.Count - MaxRecentHits);
        }
    }

    /// <summary>Message de chat et heure locale de réception.</summary>
    public sealed class ChatLine
    {
        public int PlayerId;
        public string Name;
        public string Text;
        public DateTime ReceivedAt;
    }

    /// <summary>Ce que le client sait du serveur : connexion, room, scores, résultats. Thread principal uniquement.</summary>
    public sealed class Session
    {
        internal const int MaxChatLines = 100;

        private NetClient _net;
        // Outil de debug : un faux serveur prend la place de la connexion.
        private Func<Message, bool> _demo;
        private readonly Queue<Message> _demoInbox = new Queue<Message>();

        public bool IsDemo => _demo != null;
        public bool IsConnecting => _net != null && PlayerId == 0;
        public bool IsConnected => _net != null && PlayerId != 0;
        public int PlayerId { get; private set; }
        /// <summary>Faux avec un serveur plus ancien que le mod.</summary>
        public bool CanSetHost { get; private set; }
        public string PlayerName { get; private set; }
        /// <summary>Adresse du serveur de la connexion en cours.</summary>
        public string Address { get; private set; }
        public List<RoomSummary> Rooms { get; private set; } = new List<RoomSummary>();
        /// <summary>Change à chaque liste de rooms reçue.</summary>
        public int RoomsVersion { get; private set; }
        public RoomInfo Room { get; private set; }
        public MemberInfo Me => Room?.Members.Find(m => m.Id == PlayerId);
        public bool IsHost => Me?.IsHost ?? false;
        /// <summary>Heure locale (realtimeSinceStartup) du lancement automatique, ou null.</summary>
        public float? StartsAt { get; private set; }
        public Dictionary<int, LiveScore> Scores { get; } = new Dictionary<int, LiveScore>();
        public MatchResults Results { get; private set; }
        /// <summary>Messages de la room courante, du plus ancien au plus récent.</summary>
        public List<ChatLine> Chat { get; } = new List<ChatLine>();

        /// <summary>Message destiné au joueur (erreur, exclusion...).</summary>
        public event Action<string> Notice;
        /// <summary>Affiche un message au joueur, comme ceux du serveur.</summary>
        internal void Notify(string text) => Notice?.Invoke(text);
        public event Action RoomChanged;
        public event Action<ChatMessage> ChatReceived;
        public event Action<EmoteMessage> EmoteReceived;
        public event Action<Roulette> RouletteStarted;
        public event Action<Scoreboard> ScoresReceived;
        public event Action<MatchLoad> MatchLoading;
        public event Action<MatchGo> MatchStarting;
        /// <summary>Fin de partie : résultats reçus, ou partie annulée (argument null).</summary>
        public event Action<MatchResults> MatchOver;

        public void Connect(string address, string name)
        {
            Disconnect();
            if (!GameServer.IsDevelopment) address = GameServer.Address;
            if (!TryParseAddress(address, out string host, out int port))
            {
                Notice?.Invoke("Invalid address. Expected format: address:port");
                return;
            }
            Address = address.Trim();
            _net = new NetClient(host, port, name);
        }

        public static bool TryParseAddress(string address, out string host, out int port)
        {
            address = (address ?? "").Trim();
            port = ProtocolInfo.DefaultPort;
            host = address;
            int colon = address.LastIndexOf(':');
            if (colon >= 0 && address.IndexOf(':') == colon)
            {
                host = address.Substring(0, colon);
                if (!int.TryParse(address.Substring(colon + 1), out port)) return false;
            }
            return host.Length > 0 && port > 0 && port < 65536;
        }

        public void Disconnect()
        {
            _net?.Dispose();
            _net = null;
            _demo = null;
            _demoInbox.Clear();
            PlayerId = 0;
            Rooms.Clear();
            SetRoom(null);
        }

        public void Send(Message message)
        {
            if (_demo == null) _net?.Send(message);
            else if (!_demo(message)) Disconnect();
        }

        /// <summary>Remplace la connexion par un faux serveur, qui reçoit tout ce que le joueur envoie.</summary>
        internal void StartDemo(Func<Message, bool> server)
        {
            Disconnect();
            _demo = server;
            PlayerId = DemoServer.PlayerId;
            CanSetHost = true;
            PlayerName = "You";
            Address = GameServer.Address;
        }

        /// <summary>Comme sur le réseau, le message est traité à la prochaine image, et non au milieu d'un affichage.</summary>
        internal void ReceiveDemo(Message message) => _demoInbox.Enqueue(Wire.Decode(Wire.Encode(message).Skip(4).ToArray()));

        public void DismissResults() => Results = null;

        public void Update()
        {
            while (_demoInbox.Count > 0) Handle(_demoInbox.Dequeue());
            // Lu avant de vider la file : sinon un dernier message arrivé entre les deux serait perdu.
            bool closed = _net != null && _net.IsClosed;
            while (_net != null && _net.TryReceive(out var message)) Handle(message);
            if (_net == null || !closed) return;
            string reason = _net.CloseReason;
            Disconnect();
            Notice?.Invoke(reason);
        }

        private void Handle(Message message)
        {
            switch (message)
            {
                case Welcome m:
                    PlayerId = m.PlayerId;
                    PlayerName = m.Name;
                    CanSetHost = m.CanSetHost;
                    Send(new ListRooms());
                    break;
                case ServerError m:
                    if (m.Fatal) Disconnect();
                    Notice?.Invoke(m.Text);
                    break;
                case RoomList m:
                    Rooms = m.Rooms ?? new List<RoomSummary>();
                    RoomsVersion++;
                    break;
                case RoomState m:
                    SetRoom(m.Room);
                    break;
                case LeftRoom m:
                    SetRoom(null);
                    Send(new ListRooms());
                    if (!string.IsNullOrEmpty(m.Reason)) Notice?.Invoke(m.Reason);
                    break;
                case ChatMessage m:
                    Chat.Add(new ChatLine { PlayerId = m.PlayerId, Name = m.Name, Text = m.Text, ReceivedAt = DateTime.Now });
                    if (Chat.Count > MaxChatLines) Chat.RemoveAt(0);
                    ChatReceived?.Invoke(m);
                    break;
                case EmoteMessage m:
                    EmoteReceived?.Invoke(m);
                    break;
                case Roulette m:
                    RouletteStarted?.Invoke(m);
                    break;
                case MatchLoad m:
                    Results = null;
                    Scores.Clear();
                    MatchLoading?.Invoke(m);
                    break;
                case MatchGo m:
                    MatchStarting?.Invoke(m);
                    break;
                case Scoreboard m:
                    foreach (var p in m.Scores) UpdateScore(p);
                    ScoresReceived?.Invoke(m);
                    break;
                case MatchResults m:
                    Results = m;
                    MatchOver?.Invoke(m);
                    break;
                case MatchCancelled m:
                    MatchOver?.Invoke(null);
                    Notice?.Invoke(m.Reason);
                    break;
            }
        }

        private void SetRoom(RoomInfo room)
        {
            if (room == null)
            {
                Scores.Clear();
                Results = null;
            }
            if (room?.Id != Room?.Id) Chat.Clear();
            Room = room;
            StartsAt = room?.StartsInMs == null ? (float?)null : Time.realtimeSinceStartup + room.StartsInMs.Value / 1000f;
            RoomChanged?.Invoke();
        }

        private void UpdateScore(PlayerScore p)
        {
            if (!Scores.TryGetValue(p.PlayerId, out var live)) Scores[p.PlayerId] = live = new LiveScore();
            live.Apply(p);
        }
    }
}
