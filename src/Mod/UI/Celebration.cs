using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>
    /// End of a match: confetti for the winners, tomatoes for the losers, and a banner. Played once per result, then the scores are readable again.
    /// Like the emotes, everything follows from the age of the effect.
    /// </summary>
    internal sealed class Celebration
    {
        private const float Duration = 8f, BannerSeconds = 5f, FadeSeconds = 1.2f;
        private const int Falling = 110, Shot = 80, Tomatoes = 14;

        private static readonly Color[] Party = { Theme.Fire, Theme.Ice, Theme.Gold, Theme.Good, new Color(0.82f, 0.48f, 1f), Color.white };

        private readonly EmoteView _emotes;
        private MatchResults _results;
        private float _start;

        public Celebration(EmoteView emotes) { _emotes = emotes; }

        /// <summary>Time since this result was first celebrated.</summary>
        private float Begin(MatchResults results)
        {
            if (!ReferenceEquals(results, _results))
            {
                _results = results;
                _start = Time.realtimeSinceStartup;
            }
            return Time.realtimeSinceStartup - _start;
        }

        /// <param name="winners">Area that gets the confetti, or null.</param>
        /// <param name="losers">Area that gets the tomatoes, or null.</param>
        /// <param name="banner">Text across the screen, or null.</param>
        public void Draw(MatchResults results, Rect? winners, Rect? losers, string banner, string subtitle, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            float t = Begin(results);
            if (t > Duration) return;
            float fade = Mathf.Clamp01((Duration - t) / FadeSeconds);
            if (losers is Rect low) _emotes.Pelt(low, results.MatchId, Tomatoes, t - 0.8f, fade);
            if (winners is Rect high) Confetti(high, results.MatchId, t, fade, results.Winner == Team.None ? Party : new[] { color, Color.Lerp(color, Color.white, 0.5f), Theme.Gold, Color.white });
            if (banner != null && t < BannerSeconds) Banner(banner, subtitle, color, t);
        }

        private static void Banner(string text, string subtitle, Color color, float t)
        {
            float fade = Mathf.Clamp01(t / 0.2f) * Mathf.Clamp01((BannerSeconds - t) / 0.5f), y = Theme.Height * 0.36f;
            // On green, the band is opaque: it opens instead of fading in.
            float open = Theme.Solid ? 240 * fade : 240;
            var band = new Rect(0, y - open / 2, Theme.Width, open);
            Theme.Fill(band, new Color(0.01f, 0.015f, 0.05f, Theme.Solid ? 1 : 0.82f * fade));
            Theme.Fill(new Rect(0, band.y, Theme.Width, 4), Theme.Fade(color, fade));
            Theme.Fill(new Rect(0, band.yMax - 4, Theme.Width, 4), Theme.Fade(color, fade));
            Theme.Glow(new Vector2(Theme.Width / 2, y), 700, Theme.Fade(color, 0.35f * fade));

            if (Theme.Solid && fade < 1) return;

            // Scaled by the matrix: one font size per frame would fill the memory of the font.
            var matrix = GUI.matrix;
            var center = new Vector3(Theme.Width / 2, y - 14);
            float scale = Mathf.Max(0.01f, EmoteView.Pop(t / 0.45f) * (1 + 0.02f * Mathf.Sin(t * 5))); // a zero matrix is refused
            GUI.matrix = matrix * Matrix4x4.Translate(center) * Matrix4x4.Scale(new Vector3(scale, scale, 1)) * Matrix4x4.Translate(-center);
            Theme.Label(new Rect(40, y - 84, Theme.Width - 80, 140), text, 84, Theme.Fade(color, fade), true, TextAnchor.MiddleCenter);
            GUI.matrix = matrix;
            if (!string.IsNullOrEmpty(subtitle))
                Theme.Label(new Rect(0, y + 54, Theme.Width, 48), subtitle, 36, new Color(1, 1, 1, fade), true, TextAnchor.MiddleCenter);
        }

        private static void Confetti(Rect r, int seed, float t, float fade, Color[] colors)
        {
            for (int i = 0; i < Falling; i++)
            {
                float local = t - 0.5f - EmoteView.Noise(seed, i) * 4;
                if (local < 0) continue;
                float x = r.x + r.width * EmoteView.Noise(seed, i + 300) + Mathf.Sin(local * 2.4f + i) * 34;
                Piece(r, new Vector2(x, r.y + local * (190 + 160 * EmoteView.Noise(seed, i + 600))), seed, i, local, fade, colors);
            }
            // Two cannons in the bottom corners. Air slows the confetti down, then it falls.
            for (int i = 0; i < Shot; i++)
            {
                float local = t - 0.05f - 0.25f * EmoteView.Noise(seed, i + 900);
                if (local < 0) continue;
                bool left = i % 2 == 0;
                float angle = Mathf.Lerp(55, 85, EmoteView.Noise(seed, i + 1200)) * Mathf.Deg2Rad, speed = r.height * Mathf.Lerp(1.1f, 2.3f, EmoteView.Noise(seed, i + 1500));
                float braked = (1 - Mathf.Exp(-1.8f * local)) / 1.8f * speed;
                var at = new Vector2(left ? r.x + Mathf.Cos(angle) * braked : r.xMax - Mathf.Cos(angle) * braked, r.yMax - Mathf.Sin(angle) * braked + 130 * local * local);
                Piece(r, at, seed, i + 2000, local, fade, colors);
            }
        }

        /// <summary>A spinning piece of paper: it gets thinner, then wider.</summary>
        private static void Piece(Rect r, Vector2 at, int seed, int i, float t, float fade, Color[] colors)
        {
            if (!r.Contains(at)) return;
            float width = 12 + 8 * EmoteView.Noise(seed, i + 3000), height = 8, spin = 3 + 6 * EmoteView.Noise(seed, i + 3300);
            float flip = Mathf.Cos(t * spin + i);
            var color = Color.Lerp(colors[i % colors.Length], Color.black, flip < 0 ? 0.25f : 0);
            if (Theme.Solid && color.g > color.r && color.g > color.b) color = Theme.Gold; // green confetti would be keyed out
            var matrix = GUI.matrix;
            GUI.matrix = matrix * Matrix4x4.Translate(at) * Matrix4x4.Rotate(Quaternion.Euler(0, 0, (t * spin * 40 + i * 47) % 360));
            Theme.Fill(new Rect(-width / 2, -height * Mathf.Abs(flip) / 2, width, Mathf.Max(1, height * Mathf.Abs(flip))), Theme.Fade(color, fade));
            GUI.matrix = matrix;
        }
    }
}
