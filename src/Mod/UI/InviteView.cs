using TournoiDelom.Game;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>Invitations: spots a link in the clipboard and offers to join the room, with nothing to type.</summary>
    internal sealed class InviteView
    {
        private const float PollInterval = 1f;
        public const float BannerHeight = 76f;

        private readonly Session _session;
        private string _clipboard, _own;
        private float _nextPoll;

        // Accepted invitation: waits for the connection, then for the room list, to know whether a password is needed.
        private Invitation _joining;
        private int _roomsVersion;

        /// <summary>Invitation to offer, or null.</summary>
        public Invitation Found { get; private set; }
        public bool IsJoining => _joining != null;
        /// <summary>Private room: its password is still needed.</summary>
        public event System.Action<string> PasswordNeeded;

        public InviteView(Session session) { _session = session; }

        public void Update(bool available)
        {
            if (_joining != null) Continue();
            if (Found != null && _session.Room?.Id == Found.Code) Found = null; // joined another way
            if (!available || _session.Room != null || !Application.isFocused || Time.realtimeSinceStartup < _nextPoll) return;
            _nextPoll = Time.realtimeSinceStartup + PollInterval;
            string text = GUIUtility.systemCopyBuffer;
            if (text == _clipboard) return;
            _clipboard = text;
            // Don't offer players their own link.
            var invitation = text == _own ? null : Invitation.Find(text);
            Found = invitation != null && GameServer.Accepts(invitation.Address) ? invitation : null;
        }

        public void Copy(string address, string code)
        {
            GUIUtility.systemCopyBuffer = _own = new Invitation(address, code).ToString();
        }

        private void Continue()
        {
            if (_session.Room != null || (!_session.IsConnected && !_session.IsConnecting)) _joining = null; // arrived, or failure already announced
            else if (_session.IsConnected && _session.RoomsVersion != _roomsVersion)
            {
                string code = _joining.Code;
                _joining = null;
                if (_session.Rooms.Exists(r => r.Id == code && r.IsPrivate))
                {
                    _session.Notify("This room is private: enter its password.");
                    PasswordNeeded?.Invoke(code);
                }
                else _session.Send(new JoinRoom { RoomId = code });
            }
        }

        private void Join(string name)
        {
            _joining = Found;
            Found = null;
            _roomsVersion = _session.RoomsVersion;
            if (_session.IsConnected && _session.Address == _joining.Address) _session.Send(new ListRooms());
            else _session.Connect(_joining.Address, name);
        }

        /// <summary>Returns the server address if the player just accepted, otherwise null.</summary>
        public string DrawBanner(Rect r, string name, bool nameValid)
        {
            Theme.Glass(r);
            Theme.Outline(r, Theme.Good);
            string text = IsJoining ? "Joining…" : "Invitation to room " + Found.Code;
            string details = IsJoining ? "" : nameValid ? GameServer.IsDevelopment ? "Server " + Found.Address : "You will join as " + name + "." : "Enter your name below to join.";
            Theme.Label(new Rect(r.x + 24, r.y + 8, r.width - 320, 34), text, 24, Theme.Text, true);
            Theme.Label(new Rect(r.x + 24, r.y + 41, r.width - 320, 26), details, 19, nameValid ? Theme.Muted : Theme.Warn);
            if (IsJoining) return null;
            if (Theme.Button(new Rect(r.xMax - 124, r.y + 14, 110, r.height - 28), "Ignore", Theme.Line, true, 20))
            {
                Found = null;
                return null;
            }
            if (!Theme.Button(new Rect(r.xMax - 284, r.y + 14, 150, r.height - 28), "Join", Theme.Good, nameValid, 24)) return null;
            string address = Found.Address;
            Join(name);
            return address;
        }
    }
}
