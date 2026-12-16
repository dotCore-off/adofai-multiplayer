using System;
using System.Collections.Generic;
using System.Linq;
using TournoiDelom.Game;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.Net
{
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

    /// <summary>Chat message and the local time it arrived.</summary>
    public sealed class ChatLine
    {
        public int PlayerId;
        public string Name;
        public string Text;
        public DateTime ReceivedAt;
    }

    /// <summary>What the client knows about the server: connection, room, scores, results. Main thread only.</summary>
    public sealed class Session
    {
        internal const int MaxChatLines = 100;

        private NetClient _net;
        // UI preview: a fake server takes the place of the connection.
        private Func<Message, bool> _demo;
        private readonly Queue<Message> _demoInbox = new Queue<Message>();
        /// <summary>Connection without a name: the server is asked which accounts it uses.</summary>
        private bool _asking;
        private bool _signedIn;

        public bool IsDemo => _demo != null;
        public bool IsConnecting => _net != null && PlayerId == 0;
        public bool IsConnected => _net != null && PlayerId != 0;
        public int PlayerId { get; private set; }
        /// <summary>The server takes the Steam account of the player, instead of a name of their choice. Null until it has said so.</summary>
        public bool? UsesSteam { get; private set; }
        /// <summary>Why the last connection failed, or null.</summary>
        public string Error { get; private set; }
        /// <summary>False with a server older than the mod.</summary>
        public bool CanSetHost { get; private set; }
        public string PlayerName { get; private set; }
        public string Address { get; private set; }
        public List<RoomSummary> Rooms { get; private set; } = new List<RoomSummary>();
        /// <summary>Changes with every room list received.</summary>
        public int RoomsVersion { get; private set; }
        public RoomInfo Room { get; private set; }
        public MemberInfo Me => Room?.Members.Find(m => m.Id == PlayerId);
        public bool IsHost => Me?.IsHost ?? false;
        /// <summary>Local time (realtimeSinceStartup) of the automatic start, or null.</summary>
        public float? StartsAt { get; private set; }
        public Dictionary<int, LiveScore> Scores { get; } = new Dictionary<int, LiveScore>();
        public MatchResults Results { get; private set; }
        /// <summary>Messages of the current room, oldest first.</summary>
        public List<ChatLine> Chat { get; } = new List<ChatLine>();

        /// <summary>Message for the player (error, kick…).</summary>
        public event Action<string> Notice;
        /// <summary>Shows a message to the player, like those of the server.</summary>
        internal void Notify(string text) => Notice?.Invoke(text);
        public event Action RoomChanged;
        public event Action<ChatMessage> ChatReceived;
        public event Action<EmoteMessage> EmoteReceived;
        public event Action<Roulette> RouletteStarted;
        public event Action<Scoreboard> ScoresReceived;
        public event Action<MatchLoad> MatchLoading;
        public event Action<MatchGo> MatchStarting;
        /// <summary>End of a match: results, or null if it was cancelled.</summary>
        public event Action<MatchResults> MatchOver;

        /// <param name="name">Name typed by the player. Without one, the server says in <see cref="UsesSteam"/> whether it needs it.</param>
        public void Connect(string address, string name = null)
        {
            Disconnect();
            Error = null;
            _asking = name == null;
            _signedIn = false;
            if (!GameServer.IsDevelopment) address = GameServer.Address;
            if (!TryParseAddress(address, out string host, out int port))
            {
                Notice?.Invoke("Invalid address. Expected format: address:port");
                return;
            }
            Address = address.Trim();
            _net = new NetClient(host, port, name, knowsAccounts: true);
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

        /// <summary>Replaces the connection with a fake server, which receives everything the player sends.</summary>
        internal void StartDemo(Func<Message, bool> server)
        {
            Disconnect();
            _demo = server;
            PlayerId = DemoServer.PlayerId;
            CanSetHost = true;
            PlayerName = "You";
            Address = GameServer.Address;
        }

        /// <summary>As on the network, the message is handled on the next frame and not in the middle of a draw.</summary>
        internal void ReceiveDemo(Message message) => _demoInbox.Enqueue(Wire.Decode(Wire.Encode(message).Skip(4).ToArray()));

        public void DismissResults() => Results = null;

        public void Update()
        {
            while (_demoInbox.Count > 0) Handle(_demoInbox.Dequeue());
            // Read before emptying the queue: otherwise a last message arriving in between would be lost.
            bool closed = _net != null && _net.IsClosed;
            while (_net != null && _net.TryReceive(out var message)) Handle(message);
            if (_net == null || !closed) return;
            Fail(_net.CloseReason);
        }

        /// <summary>A connection that the player didn't ask for fails without a message: the lobby shows <see cref="Error"/>.</summary>
        private void Fail(string reason)
        {
            bool quiet = _asking && PlayerId == 0;
            Disconnect();
            Error = reason;
            if (!quiet) Notice?.Invoke(reason);
        }

        private void OnAccounts(bool steam)
        {
            UsesSteam = steam;
            if (!steam)
            {
                Disconnect();
                return;
            }
            var ticket = _signedIn ? null : SteamAccount.GetTicket();
            if (ticket == null)
            {
                Fail("This server uses Steam accounts. Start the game from Steam to join.");
                return;
            }
            _signedIn = true;
            Send(new Hello { Protocol = ProtocolInfo.Version, Name = SteamAccount.Name, SteamTicket = ticket, StartsManually = true, KnowsAccounts = true });
        }

        private void Handle(Message message)
        {
            switch (message)
            {
                case Accounts m:
                    OnAccounts(m.Steam);
                    break;
                case Welcome m:
                    UsesSteam = _signedIn;
                    PlayerId = m.PlayerId;
                    PlayerName = m.Name;
                    CanSetHost = m.CanSetHost;
                    Send(new ListRooms());
                    break;
                case ServerError m:
                    if (!m.Fatal) Notice?.Invoke(m.Text);
                    else if (_asking && !_signedIn && PlayerId == 0) OnAccounts(steam: false); // before 1.14.0, a server only refuses the missing name
                    else Fail(m.Text);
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
