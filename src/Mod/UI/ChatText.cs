using System.Collections.Generic;
using TournoiDelom.Game;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>
    /// Message de chat mis en page une fois pour toutes : heure, pseudo, puis texte et emojis, avec retours à la ligne.
    /// L'IMGUI ne sait pas placer une image au milieu d'un texte.
    /// </summary>
    internal sealed class ChatText
    {
        private const int Size = 20;
        private const float LineHeight = 28, EmojiSize = 25, EmojiGap = 2;

        private enum Part { Stamp, Name, Text }

        private struct Piece
        {
            public Rect Rect;
            public string Text, Emoji;
            public Part Part;
        }

        private readonly List<Piece> _pieces = new List<Piece>();
        private readonly float _limit;
        // Morceau en cours : du texte d'une seule couleur, sur une seule ligne.
        private string _run = "";
        private Part _part;
        private float _x, _y;

        public float Width { get; private set; }
        public float Height => _y + LineHeight;

        /// <param name="stamp">Heure, ou null.</param>
        /// <param name="name">Null pour une annonce du serveur.</param>
        public ChatText(string stamp, string name, string text, float width)
        {
            _limit = width;
            if (stamp != null) Add(stamp + "  ", Part.Stamp);
            if (name != null) Add(name + ": ", Part.Name);
            foreach (var (words, emoji) in Emojis.Split(text ?? ""))
            {
                if (emoji == null) Add(words, Part.Text);
                else AddEmoji(emoji);
            }
            Flush();
        }

        public void Draw(Vector2 at, Color name, Color text)
        {
            if (Event.current.type != EventType.Repaint) return;
            foreach (var piece in _pieces)
            {
                var r = new Rect(at.x + piece.Rect.x, at.y + piece.Rect.y, piece.Rect.width, piece.Rect.height);
                if (piece.Emoji != null) GUI.DrawTexture(r, Sprites.Get(piece.Emoji));
                else Theme.Label(r, piece.Text, Size, piece.Part == Part.Stamp ? Theme.Muted : piece.Part == Part.Name ? name : text);
            }
        }

        // ---- Mise en page ----

        private void Add(string text, Part part)
        {
            if (part != _part) Flush();
            _part = part;
            for (int from = 0; from < text.Length;)
            {
                int to = WordEnd(text, from);
                Place(text.Substring(from, to - from));
                from = to;
            }
        }

        /// <summary>Fin du mot, espaces compris. Les langues sans espaces se coupent après chaque caractère.</summary>
        private static int WordEnd(string text, int from)
        {
            int i = from;
            while (i < text.Length && text[i] != ' ')
                if (text[i++] >= 0x2E80 && !char.IsHighSurrogate(text[i - 1])) break;
            while (i < text.Length && text[i] == ' ') i++;
            return i;
        }

        private void Place(string word)
        {
            string visible = word.TrimEnd(' ');
            if (_x + Measure(_run + visible) <= _limit)
            {
                _run += word;
                return;
            }
            if (_x > 0 || _run.Length > 0) NewLine();
            // Un mot plus long que la ligne est coupé là où elle s'arrête.
            while (Measure(visible) > _limit && visible.Length > 1)
            {
                int low = 1, high = visible.Length - 1;
                while (low < high)
                {
                    int mid = (low + high + 1) / 2;
                    if (Measure(visible.Substring(0, mid)) <= _limit) low = mid;
                    else high = mid - 1;
                }
                if (low > 1 && char.IsHighSurrogate(visible[low - 1])) low--;
                _run = visible.Substring(0, low);
                NewLine();
                visible = visible.Substring(low);
                word = word.Substring(low);
            }
            _run = word;
        }

        private void AddEmoji(string name)
        {
            Flush();
            if (_x > 0 && _x + EmojiSize > _limit) NewLine();
            _pieces.Add(new Piece { Rect = new Rect(_x + EmojiGap, _y + (LineHeight - EmojiSize) / 2, EmojiSize, EmojiSize), Emoji = name });
            Advance(EmojiSize + 2 * EmojiGap);
        }

        private void Flush()
        {
            if (_run.Length == 0) return;
            float width = Measure(_run);
            _pieces.Add(new Piece { Rect = new Rect(_x, _y, width + 1, LineHeight), Text = _run, Part = _part });
            _run = "";
            Advance(width);
        }

        private void Advance(float width)
        {
            _x += width;
            Width = Mathf.Max(Width, _x);
        }

        private void NewLine()
        {
            Flush();
            _x = 0;
            _y += LineHeight;
        }

        /// <summary>Les espaces de fin sont comptés à part : l'IMGUI peut les ignorer, et le morceau suivant collerait au texte.</summary>
        private static float Measure(string text)
        {
            string visible = text.TrimEnd(' ');
            float width = visible.Length == 0 ? 0 : Theme.TextWidth(visible, Size);
            return width + (text.Length - visible.Length) * Size * 0.274f; // largeur de l'espace dans Segoe UI
        }
    }
}
