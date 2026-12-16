using TournoiDelom.Game;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>Invitations : repère un lien dans le presse-papiers et propose de rejoindre la room, sans rien à saisir.</summary>
    internal sealed class InviteView
    {
        private const float PollInterval = 1f;
        public const float BannerHeight = 76f;

        private readonly Session _session;
        private string _clipboard, _own;
        private float _nextPoll;

        // Invitation acceptée : on attend la connexion, puis la liste des rooms pour savoir s'il faut un mot de passe.
        private Invitation _joining;
        private int _roomsVersion;

        /// <summary>Invitation à proposer, ou null.</summary>
        public Invitation Found { get; private set; }
        public bool IsJoining => _joining != null;
        /// <summary>Room privée : il reste à saisir son mot de passe.</summary>
        public event System.Action<string> PasswordNeeded;

        public InviteView(Session session) { _session = session; }

        public void Update(bool available)
        {
            if (_joining != null) Continue();
            if (Found != null && _session.Room?.Id == Found.Code) Found = null; // rejointe autrement
            if (!available || _session.Room != null || !Application.isFocused || Time.realtimeSinceStartup < _nextPoll) return;
            _nextPoll = Time.realtimeSinceStartup + PollInterval;
            string text = GUIUtility.systemCopyBuffer;
            if (text == _clipboard) return;
            _clipboard = text;
            // Son propre lien ne se propose pas à soi-même.
            var invitation = text == _own ? null : Invitation.Find(text);
            Found = invitation != null && GameServer.Accepts(invitation.Address) ? invitation : null;
        }

        public void Copy(string address, string code)
        {
            GUIUtility.systemCopyBuffer = _own = new Invitation(address, code).ToString();
        }

        private void Continue()
        {
            if (_session.Room != null || (!_session.IsConnected && !_session.IsConnecting)) _joining = null; // arrivé, ou échec déjà annoncé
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

        /// <summary>Renvoie l'adresse du serveur si le joueur vient d'accepter, sinon null.</summary>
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
