using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>Chat de la room, partagé par tous les écrans qui l'affichent.</summary>
    internal sealed class ChatView
    {
        private const string FieldId = "chat";

        private readonly Session _session;
        private Vector2 _scroll;
        private string _draft = "";
        private bool _scrollToEnd, _focusRequested;
        private Vector2 _size;

        /// <summary>Messages reçus pendant que le chat n'était pas affiché.</summary>
        public int Unread { get; private set; }

        public ChatView(Session session)
        {
            _session = session;
            session.ChatReceived += m =>
            {
                _scrollToEnd = true;
                if (m.PlayerId != 0 && m.PlayerId != session.PlayerId) Unread++;
            };
            session.RoomChanged += () =>
            {
                if (session.Room != null) return;
                Unread = 0;
                _draft = "";
            };
        }

        /// <param name="stamped">Affiche l'heure de chaque message.</param>
        public void Draw(Rect r, bool stamped = false)
        {
            Unread = 0;
            Theme.Glass(r);

            var view = new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - 78);
            if (view.size != _size)
            {
                _size = view.size; // autre écran : la position de défilement n'a plus de sens
                _scrollToEnd = true;
            }
            float width = view.width - 20, total = 0;
            foreach (var m in _session.Chat) total += Theme.ParagraphHeight(Line(m, stamped), width) + 4;
            if (_scrollToEnd && Event.current.type == EventType.Repaint)
            {
                _scroll.y = Mathf.Max(0, total - view.height);
                _scrollToEnd = false;
            }
            if (_session.Chat.Count == 0) Theme.Label(view, "No messages yet. Say hi!", 20, Theme.Muted, false, TextAnchor.MiddleCenter);

            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, width, total));
            float y = 0;
            foreach (var m in _session.Chat)
            {
                string line = Line(m, stamped);
                float h = Theme.ParagraphHeight(line, width);
                var cell = new Rect(0, y, width, h);
                Theme.Paragraph(cell, line, m.PlayerId == 0 ? Theme.Muted : Theme.Text);
                // Le début est redessiné exactement par-dessus : pseudo en couleur, puis heure en gris.
                string stamp = stamped ? Stamp(m) : "";
                if (m.PlayerId != 0) Theme.Paragraph(cell, stamp + m.Name + ":", NameColor(m));
                if (stamped) Theme.Paragraph(cell, stamp, Theme.Muted);
                y += h + 4;
            }
            GUI.EndScrollView();

            DrawInput(new Rect(r.x + 16, r.yMax - 58, r.width - 32, 44));
        }

        private static string Stamp(ChatLine m) => m.ReceivedAt.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) + "  ";

        private static string Line(ChatLine m, bool stamped) =>
            (stamped ? Stamp(m) : "") + (m.PlayerId == 0 ? m.Text : m.Name + ": " + m.Text);

        internal Color NameColor(ChatLine m)
        {
            var room = _session.Room;
            var member = room?.Members.Find(x => x.Id == m.PlayerId);
            if (member != null && room.Settings.Teams && !member.IsSpectator) return Theme.Of(member.Team);
            return m.PlayerId == _session.PlayerId ? Theme.Ice : Theme.Gold;
        }

        private void DrawInput(Rect r)
        {
            var e = Event.current;
            bool focused = GUI.GetNameOfFocusedControl() == FieldId;
            // Lu avant le champ de texte, qui sinon consommerait la touche.
            bool send = focused && e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
            if (send) e.Use();

            _draft = Theme.Field(new Rect(r.x, r.y, r.width - 106, r.height), FieldId, _draft, ProtocolInfo.ChatMaxLength, "Write a message…");
            if (_focusRequested && e.type == EventType.Repaint)
            {
                _focusRequested = false;
                GUI.FocusControl(FieldId);
            }

            bool hasText = _draft.Trim().Length > 0;
            send |= Theme.Button(new Rect(r.xMax - 96, r.y, 96, r.height), "Send", Theme.Ice, hasText, 20);
            if (!send || !hasText) return;
            _session.Send(new SendChat { Text = _draft });
            _draft = "";
            _focusRequested = true;
        }
    }
}
