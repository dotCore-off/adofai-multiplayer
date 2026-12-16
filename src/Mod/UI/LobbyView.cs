using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>Screens outside a room: connection, room list, creation.</summary>
    internal sealed class LobbyView
    {
        private const float ListRefreshInterval = 3f;
        private const float RowHeight = 84f;

        private readonly Session _session;
        private string _name, _server;
        /// <summary>The server was asked for its accounts, with no success since.</summary>
        private bool _asked;
        private float _nextRefresh;
        private Vector2 _scroll;

        private string _selectedRoom, _joinCode = "", _joinPassword = "";
        private string _roomName = "", _roomPassword = "";
        private bool _private;
        private int _maxPlayers = 8;
        private readonly RoomSettings _settings = new RoomSettings();

        private readonly InviteView _invites;

        public LobbyView(Session session, InviteView invites)
        {
            _invites = invites;
            invites.PasswordNeeded += code =>
            {
                _selectedRoom = _joinCode = code;
                _joinPassword = "";
            };
            _session = session;
            _name = Main.Settings.PlayerName;
            _server = GameServer.Address;
        }

        public void Draw(Rect area)
        {
            if (_session.IsConnected)
            {
                _asked = false;
                DrawBrowser(area);
            }
            else if (_session.UsesSteam == false || (GameServer.IsDevelopment && _asked && !_session.IsConnecting)) DrawConnect(area);
            else DrawSignIn(area);
        }

        private bool Invited => _invites.Found != null || _invites.IsJoining;

        private void DrawInvitation(Rect r, string name)
        {
            name = name.Trim();
            string address = _invites.DrawBanner(r, name, name.Length >= ProtocolInfo.NameMinLength);
            if (address != null) Remember(name, address);
        }

        private void Remember(string name, string server)
        {
            if (_session.UsesSteam != true) Main.Settings.PlayerName = _name = name;
            if (GameServer.IsDevelopment) Main.Settings.Server = _server = server;
            Main.SaveSettings();
        }

        // ---- Connection ----

        /// <summary>Connects by itself: with Steam accounts, the player has nothing to type.</summary>
        private void DrawSignIn(Rect area)
        {
            bool retry = false;
            if (_asked && !_session.IsConnecting)
            {
                var card = new Rect(area.center.x - 330, area.center.y - 130, 660, 260);
                Theme.Glass(card);
                float x = card.x + 50, w = card.width - 100;
                Theme.Label(new Rect(x, card.y + 30, w, 50), "Not connected", 34, Theme.Text, true);
                Theme.Paragraph(new Rect(x, card.y + 90, w, 60), _session.Error ?? "", Theme.Warn);
                retry = Theme.Button(new Rect(x, card.yMax - 94, w, 60), "Try again", Theme.Fire);
            }
            else Theme.Label(area, "Connecting…", 28, Theme.Muted, false, TextAnchor.MiddleCenter);
            if (_asked && !retry) return;
            _asked = true;
            _session.Connect(_server);
        }

        private void DrawConnect(Rect area)
        {
            bool dev = GameServer.IsDevelopment;
            float height = dev ? 520 : 404;
            var card = new Rect(area.center.x - 330, area.center.y - height / 2, 660, height);
            if (Invited) DrawInvitation(new Rect(card.x, card.y - InviteView.BannerHeight - 20, card.width, InviteView.BannerHeight), _name);
            Theme.Glass(card);
            float x = card.x + 50, w = card.width - 100;

            Theme.Label(new Rect(x, card.y + 36, w, 50), "Multiplayer", 40, Theme.Text, true);
            Theme.Label(new Rect(x, card.y + 112, w, 30), "Name", 22, Theme.Muted);
            _name = Theme.Field(new Rect(x, card.y + 146, w, 58), "name", _name, ProtocolInfo.NameMaxLength, "2 to 20 characters");
            if (dev)
            {
                Theme.Label(new Rect(x, card.y + 228, w, 30), "Server (local development)", 22, Theme.Muted);
                _server = Theme.Field(new Rect(x, card.y + 262, w, 58), "server", _server, 128, "address:port");
            }

            bool valid = (_name.Trim().Length >= ProtocolInfo.NameMinLength || _session.UsesSteam == true) && Session.TryParseAddress(_server, out _, out _);
            string label = _session.IsConnecting ? "Connecting…" : "Connect";
            bool submit = Theme.Button(new Rect(x, card.yMax - 140, w, 70), label, Theme.Fire, valid && !_session.IsConnecting, 28);
            if (!submit && !(valid && !_session.IsConnecting && EnterPressed())) return;

            Remember(_name.Trim(), _server.Trim());
            _session.Connect(_server, _name);
        }

        private static bool EnterPressed()
        {
            var e = Event.current;
            if (e.type != EventType.KeyDown || (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter)) return false;
            e.Use();
            return true;
        }

        // ---- List and creation ----

        private void DrawBrowser(Rect area)
        {
            if (Time.realtimeSinceStartup > _nextRefresh)
            {
                _nextRefresh = Time.realtimeSinceStartup + ListRefreshInterval;
                _session.Send(new ListRooms());
            }

            if (Invited) DrawInvitation(new Rect(area.x, area.y - 4, area.width, InviteView.BannerHeight), _session.PlayerName);
            else
            {
                Theme.Label(new Rect(area.x, area.y, 600, 56), "Rooms", 40, Theme.Text, true);
                bool leaves = _session.UsesSteam != true || GameServer.IsDevelopment; // a Steam account would connect again at once
                Theme.Label(new Rect(area.x + 600, area.y, area.width - (leaves ? 820 : 600), 56), _session.PlayerName, 24, Theme.Ice, true, TextAnchor.MiddleRight);
                if (leaves && Theme.Button(new Rect(area.xMax - 200, area.y + 4, 200, 48), "Disconnect", Theme.Line, true, 20))
                {
                    _asked = true;
                    _session.Disconnect();
                }
            }

            float side = 560;
            DrawList(new Rect(area.x, area.y + 80, area.width - side - 30, area.height - 80));
            DrawJoin(new Rect(area.xMax - side, area.y + 80, side, 272));
            DrawCreate(new Rect(area.xMax - side, area.y + 382, side, area.height - 382));
        }

        private void DrawList(Rect r)
        {
            Theme.Glass(r);
            var rooms = _session.Rooms;
            if (rooms.Count == 0)
            {
                Theme.Label(r, "No rooms yet. Create the first one!", 24, Theme.Muted, false, TextAnchor.MiddleCenter);
                return;
            }
            var view = new Rect(r.x + 16, r.y + 16, r.width - 32, r.height - 32);
            Theme.BeginList(view, ref _scroll, rooms.Count * RowHeight - 8);
            for (int i = 0; i < rooms.Count; i++)
            {
                var room = rooms[i];
                var row = new Rect(0, i * RowHeight, view.width, RowHeight - 8);
                bool selected = room.Id == _selectedRoom;
                bool hover = row.Contains(Event.current.mousePosition);
                Theme.Round(row, selected ? Theme.Line : hover ? Theme.Hover : Theme.Well);

                Theme.Label(new Rect(row.x + 20, row.y + 8, row.width - 330, 34), room.Name, 26, Theme.Text, true);
                string details = "Host: " + (room.HostName ?? "none") + "  ·  " + Theme.WinConditions[(int)room.WinCondition];
                if (!string.IsNullOrEmpty(room.MapTitle)) details += "  ·  " + room.MapTitle;
                Theme.Label(new Rect(row.x + 20, row.y + 42, row.width - 330, 28), details, 19, Theme.Muted);

                Theme.Label(new Rect(row.xMax - 300, row.y, 180, row.height), room.IsPrivate ? "Private" : "Public", 20,
                    room.IsPrivate ? Theme.Warn : Theme.Good, true, TextAnchor.MiddleCenter);
                Theme.Label(new Rect(row.xMax - 120, row.y + 8, 100, 34), room.Players + " / " + room.MaxPlayers, 24, Theme.Text, true, TextAnchor.MiddleRight);
                if (room.Phase != RoomPhase.Lobby)
                    Theme.Label(new Rect(row.xMax - 120, row.y + 42, 100, 28), "playing", 19, Theme.Fire, false, TextAnchor.MiddleRight);

                if (!Theme.Clicked(row)) continue;
                _selectedRoom = _joinCode = room.Id;
                _joinPassword = "";
            }
            GUI.EndScrollView();
        }

        private void DrawJoin(Rect r)
        {
            Theme.Glass(r);
            float x = r.x + 28, w = r.width - 56;
            Theme.Label(new Rect(x, r.y + 18, w, 40), "Join", 28, Theme.Text, true);
            _joinCode = Theme.Field(new Rect(x, r.y + 70, 200, 50), "code", _joinCode, 5, "Code").ToUpperInvariant();
            var room = _session.Rooms.Find(x2 => x2.Id == _joinCode);
            bool needsPassword = room != null && room.IsPrivate;
            if (needsPassword)
                _joinPassword = Theme.Field(new Rect(x + 216, r.y + 70, w - 216, 50), "joinpw", _joinPassword, ProtocolInfo.PasswordMaxLength, "Password", true);
            else if (room != null)
                Theme.Label(new Rect(x + 216, r.y + 70, w - 216, 50), room.Name, 22, Theme.Muted);

            bool ok = _joinCode.Length == 5 && (!needsPassword || _joinPassword.Length > 0);
            bool play = Theme.Button(new Rect(x, r.yMax - 88, w * 0.42f - 8, 60), "Join", Theme.Ice, ok);
            var tournament = new Rect(x + w * 0.42f + 8, r.yMax - 88, w * 0.58f - 8, 60);
            bool show = Theme.Button(tournament, "Join as tournament view", Theme.Line, ok, 20);
            Theme.Tip(tournament, Help.TournamentJoin);
            if (play || show) _session.Send(new JoinRoom { RoomId = _joinCode, Password = needsPassword ? _joinPassword : null, Tournament = show });
        }

        private void DrawCreate(Rect r)
        {
            Theme.Glass(r);
            float x = r.x + 28, w = r.width - 56, y = r.y + 18;
            Theme.Label(new Rect(x, y, w, 40), "Create a room", 28, Theme.Text, true);
            y += 56;
            _roomName = Theme.Field(new Rect(x, y, w, 50), "roomname", _roomName, ProtocolInfo.RoomNameMaxLength, "Name (optional)");
            y += 66;
            _private = Theme.Segments(new Rect(x, y, w, 50), new[] { "Public", "Private" }, _private ? 1 : 0, true, 20, Help.Privacy) == 1;
            y += 64;
            if (_private)
            {
                _roomPassword = Theme.Field(new Rect(x, y, w, 50), "roompw", _roomPassword, ProtocolInfo.PasswordMaxLength, "Password", true);
                y += 64;
            }
            Theme.HelpLabel(new Rect(x, y, w, 28), "The winner has the best", Help.Victory, 20);
            y += 32;
            _settings.WinCondition = (WinCondition)Theme.Segments(new Rect(x, y, w, 50), Theme.WinConditions, (int)_settings.WinCondition, true, 19, Help.WinConditions);
            y += 64;
            Theme.Label(new Rect(x, y, 200, 50), "Max players", 22, Theme.Text);
            _maxPlayers += Theme.Stepper(new Rect(x + w - 260, y, 260, 50), _maxPlayers.ToString(),
                _maxPlayers > ProtocolInfo.MinPlayers, _maxPlayers < ProtocolInfo.MaxPlayers);
            y += 60;
            Theme.HelpLabel(new Rect(x, y, 200, 50), "No-fail", Help.NoFail, 22);
            _settings.NoFail = Theme.Segments(new Rect(x + w - 260, y, 260, 50), Theme.OffOn, _settings.NoFail ? 1 : 0, true, 20, Help.NoFailOptions) == 1;

            bool ok = !_private || _roomPassword.Length > 0;
            if (Theme.Button(new Rect(x, r.yMax - 84, w, 60), "Create", Theme.Good, ok))
                _session.Send(new CreateRoom
                {
                    Name = _roomName,
                    IsPrivate = _private,
                    Password = _private ? _roomPassword : null,
                    MaxPlayers = _maxPlayers,
                    Settings = _settings.Clone()
                });
        }
    }
}
