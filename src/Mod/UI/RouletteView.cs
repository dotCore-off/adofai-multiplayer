using System.Collections.Generic;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>Roulette des maps : une bande de cartes qui défile et ralentit jusqu'à la gagnante, au même moment chez tout le monde.</summary>
    internal sealed class RouletteView
    {
        private const float CardWidth = 380, CardHeight = 150, Gap = 14, Step = CardWidth + Gap;
        /// <summary>Rang de la gagnante dans la bande : le nombre de cartes qui défilent.</summary>
        private const int Stop = 90;
        private const float SettleSeconds = 0.6f, HoldSeconds = 3f;
        private const float SpinSeconds = ProtocolInfo.RouletteMs / 1000f - SettleSeconds;

        private List<string> _titles;
        private int _winner;
        private float _start, _overshoot;

        public RouletteView(Session session)
        {
            session.RouletteStarted += m =>
            {
                if (m.Titles == null || m.Winner < 0 || m.Winner >= m.Titles.Count) return;
                _titles = m.Titles;
                _winner = m.Winner;
                _start = Time.realtimeSinceStartup;
                // S'arrête de travers, parfois presque sur la voisine, avant de se recentrer.
                _overshoot = Random.Range(-0.44f, 0.44f) * CardWidth;
            };
            session.RoomChanged += () =>
            {
                if (session.Room == null) _titles = null;
            };
        }

        private float Age => Time.realtimeSinceStartup - _start;
        public bool IsActive => _titles != null && Age < SpinSeconds + SettleSeconds + HoldSeconds;

        public void Draw()
        {
            if (!IsActive || Event.current.type != EventType.Repaint) return;
            float t = Age, end = SpinSeconds + SettleSeconds;
            float fade = Mathf.Clamp01(t / 0.25f) * Mathf.Clamp01((end + HoldSeconds - t) / 0.35f);
            bool done = t >= end;
            var center = new Vector2(Theme.Width / 2, Theme.Height / 2);

            if (Theme.Solid)
            {
                // Sur fond vert, rien de translucide : un bandeau opaque qui s'ouvre et se ferme.
                float height = 520 * fade;
                Theme.Fill(new Rect(0, center.y - height / 2, Theme.Width, height), new Color(0.03f, 0.04f, 0.09f));
            }
            else Theme.Fill(new Rect(0, 0, Theme.Width, Theme.Height), new Color(0.01f, 0.015f, 0.05f, 0.82f * fade));
            Theme.Glow(center, 620, Theme.Fade(Theme.Fire, 0.22f * fade));
            if (Theme.Solid && fade < 1) return;
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, fade);
            Theme.Label(new Rect(0, center.y - 210, Theme.Width, 70), done ? "And the map is…" : "Map roulette", 46, Theme.Text, true, TextAnchor.MiddleCenter);

            float p = Mathf.Clamp01(t / SpinSeconds), settle = Mathf.SmoothStep(0, 1, (t - SpinSeconds) / SettleSeconds);
            float offset = Stop * Step * (1 - Mathf.Pow(1 - p, 3)) + _overshoot * (p - settle);
            int first = Mathf.FloorToInt((offset - center.x) / Step), last = Mathf.CeilToInt((offset + center.x) / Step);
            for (int i = first; i <= last; i++)
            {
                float x = center.x + i * Step - offset;
                // Les cartes s'assombrissent vers les bords.
                float light = Mathf.Clamp01(1.15f - Mathf.Abs(x - center.x) / (Theme.Width * 0.55f));
                if (light <= 0) continue;
                bool winner = done && i == Stop;
                DrawCard(new Rect(x - CardWidth / 2, center.y - CardHeight / 2, CardWidth, CardHeight), (int)Mathf.Repeat(_winner + i - Stop, _titles.Count),
                    winner ? 1 : done ? light * 0.25f : light, winner, t - end);
            }
            if (done) Theme.Label(new Rect(80, center.y + CardHeight / 2 + 50, Theme.Width - 160, 64), _titles[_winner], 42, Theme.Gold, true, TextAnchor.MiddleCenter);
            else
            {
                Theme.Fill(new Rect(center.x - 2, center.y - CardHeight / 2 - 22, 4, CardHeight + 44), Theme.Gold);
                Theme.Glow(center, 130, Theme.Fade(Theme.Gold, 0.25f));
            }
            GUI.color = old;
        }

        private void DrawCard(Rect r, int index, float alpha, bool winner, float since)
        {
            var color = Color.HSVToRGB(Mathf.Repeat(index * 0.381966f, 1), 0.62f, 0.85f);
            if (winner)
            {
                float grow = 24 * Mathf.SmoothStep(0, 1, since / 0.25f);
                r = new Rect(r.x - grow, r.y - grow / 2, r.width + grow * 2, r.height + grow);
                Theme.Halo(r, Theme.Fade(Theme.Gold, 0.75f + 0.25f * Mathf.Sin(since * 8)));
            }
            Theme.Round(r, Theme.Fade(Color.Lerp(new Color(0.05f, 0.06f, 0.12f), color, 0.38f), alpha));
            Theme.Fill(new Rect(r.x + 14, r.yMax - 14, r.width - 28, 4), Theme.Fade(color, alpha));
            Theme.Outline(r, Theme.Fade(winner ? Theme.Gold : color, alpha));
            // « Artiste – Titre » : sur une carte, c'est le titre qui doit rester lisible.
            string text = _titles[index];
            int cut = text.IndexOf(" – ", System.StringComparison.Ordinal);
            float x = r.x + 18, w = r.width - 36, middle = r.center.y - 5;
            if (cut < 0)
            {
                Theme.Label(new Rect(x, middle - 24, w, 48), text, 28, new Color(1, 1, 1, alpha), true, TextAnchor.MiddleCenter);
                return;
            }
            Theme.Label(new Rect(x, middle - 34, w, 40), text.Substring(cut + 3), 28, new Color(1, 1, 1, alpha), true, TextAnchor.MiddleCenter);
            Theme.Label(new Rect(x, middle + 8, w, 28), text.Substring(0, cut), 19, new Color(1, 1, 1, alpha * 0.75f), false, TextAnchor.MiddleCenter);
        }
    }
}
