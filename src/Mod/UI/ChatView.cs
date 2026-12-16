using System.Collections.Generic;
using TournoiDelom.Game;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>Chat de la room, partagé par tous les écrans qui l'affichent.</summary>
    internal sealed class ChatView
    {
        private const string FieldId = "chat";
        private const float EmojiCell = 46;
        private const int MinEmojiColumns = 9;

        private readonly Session _session;
        private Vector2 _scroll;
        private string _draft = "";
        private bool _scrollToEnd, _focusRequested, _picking;
        private int _caretFrame;
        private Vector2 _size;
        // Mise en page des messages, gardée d'une image à l'autre.
        private readonly Dictionary<ChatLine, ChatText> _texts = new Dictionary<ChatLine, ChatText>();
        private (float Width, bool Stamped, int Screen) _textsKey;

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
                _picking = false;
            };
        }

        /// <param name="stamped">Affiche l'heure de chaque message.</param>
        /// <param name="canWrite">Faux pour ne montrer que les messages.</param>
        public void Draw(Rect r, bool stamped = false, bool canWrite = true)
        {
            Unread = 0;
            Theme.Glass(r);

            var view = new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - (canWrite ? 78 : 24));
            var input = new Rect(r.x + 16, r.yMax - 58, r.width - 32, 44);
            // Dessinés en dernier pour passer au-dessus, mais servis en premier pour les clics.
            bool repaint = Event.current.type == EventType.Repaint;
            bool picking = _picking && canWrite;
            if (picking && !repaint) DrawEmojis(view, input);
            if (view.size != _size)
            {
                _size = view.size; // autre écran : la position de défilement n'a plus de sens
                _scrollToEnd = true;
            }
            float total = 0;
            foreach (var m in _session.Chat) total += TextOf(m, stamped, view.width).Height + 4;
            if (_scrollToEnd && Event.current.type == EventType.Repaint)
            {
                _scroll.y = Mathf.Max(0, total - view.height);
                _scrollToEnd = false;
            }
            if (_session.Chat.Count == 0) Theme.Label(view, canWrite ? "No messages yet. Say hi!" : "No messages yet.", 20, Theme.Muted, false, TextAnchor.MiddleCenter);

            Theme.BeginList(view, ref _scroll, total);
            float y = 0;
            foreach (var m in _session.Chat)
            {
                var text = TextOf(m, stamped, view.width);
                if (y + text.Height >= _scroll.y && y <= _scroll.y + view.height) text.Draw(new Vector2(0, y), NameColor(m), m.PlayerId != 0 ? Theme.Text : m.Text.StartsWith(Roll.Prefix) ? Theme.Gold : Theme.Muted);
                y += text.Height + 4;
            }
            GUI.EndScrollView();

            if (!canWrite) return;
            DrawInput(input);
            if (_picking && repaint) DrawEmojis(view, input);
        }

        private ChatText TextOf(ChatLine m, bool stamped, float width)
        {
            var key = (width, stamped, Screen.height);
            if (key != _textsKey || _texts.Count > 2 * Session.MaxChatLines) _texts.Clear();
            _textsKey = key;
            if (_texts.TryGetValue(m, out var text)) return text;
            string stamp = stamped ? m.ReceivedAt.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) : null;
            return _texts[m] = new ChatText(stamp, m.PlayerId == 0 ? null : m.Name, m.Text, width);
        }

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

            float button = r.height;
            string draft = Theme.Field(new Rect(r.x, r.y, r.width - 116 - button, r.height), FieldId, _draft, ProtocolInfo.ChatMaxLength, "Write a message, or !roll");
            if (draft != _draft) _draft = Emojis.Encode(draft);
            if (e.type == EventType.Repaint) RestoreFocus(focused);

            var emoji = new Rect(r.xMax - 106 - button, r.y, button, r.height);
            Theme.Tip(emoji, Help.Emojis);
            if (Theme.Button(emoji, "", _picking ? Theme.Ice : Theme.Line)) _picking = !_picking;
            if (e.type == EventType.Repaint) GUI.DrawTexture(new Rect(emoji.center.x - 14, emoji.center.y - 14, 28, 28), Sprites.Get("smile"));

            bool hasText = _draft.Trim().Length > 0;
            send |= Theme.Button(new Rect(r.xMax - 96, r.y, 96, r.height), "Send", Theme.Ice, hasText, 20);
            if (!send || !hasText) return;
            _session.Send(new SendChat { Text = _draft });
            _draft = "";
            _picking = false;
            _focusRequested = true;
        }

        /// <summary>Après un clic ou un envoi, on continue à écrire. Le champ sélectionne tout en reprenant la main : on replace le curseur à la fin.</summary>
        private void RestoreFocus(bool focused)
        {
            if (_focusRequested)
            {
                _focusRequested = false;
                _caretFrame = Time.frameCount + 2;
                GUI.FocusControl(FieldId);
            }
            if (_caretFrame == 0 || Time.frameCount < _caretFrame) return;
            _caretFrame = 0;
            if (focused && GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl) is TextEditor editor) editor.MoveTextEnd();
        }

        /// <summary>Grille au-dessus du champ, sur les messages. Un clic ailleurs la ferme.</summary>
        private void DrawEmojis(Rect view, Rect input)
        {
            var all = Emojis.All;
            int columns = MinEmojiColumns;
            while ((all.Length + columns - 1) / columns * EmojiCell + 16 > view.height && (columns + 1) * EmojiCell + 16 <= view.width) columns++;
            float width = columns * EmojiCell + 16, height = (all.Length + columns - 1) / columns * EmojiCell + 16;
            var r = new Rect(input.xMax - width, input.y - height - 8, width, height);
            Theme.Round(r, Theme.Fade(Theme.Panel, 0.98f));
            Theme.Outline(r, new Color(1, 1, 1, 0.2f));
            var e = Event.current;
            for (int i = 0; i < all.Length; i++)
            {
                var cell = new Rect(r.x + 8 + i % columns * EmojiCell, r.y + 8 + i / columns * EmojiCell, EmojiCell, EmojiCell);
                bool hover = cell.Contains(e.mousePosition);
                if (hover) Theme.Round(cell, Theme.Hover);
                if (e.type == EventType.Repaint) GUI.DrawTexture(new Rect(cell.x + 7, cell.y + 7, EmojiCell - 14, EmojiCell - 14), Sprites.Get(all[i].Name));
                string code = Emojis.CodeOf(all[i].Name);
                Theme.Tip(cell, code);
                if (!Theme.Clicked(cell)) continue;
                if (_draft.Length + code.Length <= ProtocolInfo.ChatMaxLength) _draft += code;
                _focusRequested = true;
            }
            if (e.type != EventType.MouseDown) return;
            if (r.Contains(e.mousePosition)) e.Use();
            else if (!input.Contains(e.mousePosition)) _picking = false;
        }
    }
}
