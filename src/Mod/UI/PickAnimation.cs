using TournoiDelom.Game;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>
    /// Map qui vient d'être choisie : sa carte sort du pool, s'ouvre au centre avec le nom de l'équipe, puis retourne à sa place.
    /// Aucune transparence sur le fond : en mode stream, le vert passerait au travers.
    /// </summary>
    internal sealed class PickAnimation
    {
        private const float Width = 1000, Height = 340, BannerHeight = 84;
        private const float OpenSeconds = 0.5f, CloseAt = 2.9f, CloseSeconds = 0.45f, BannerAt = 0.35f, BannerSeconds = 0.3f;
        private const int Sparks = 36;

        private float _start;
        private int _seed;

        /// <summary>Map animée, ou null.</summary>
        public PoolMap Map { get; private set; }

        private float Age => Time.realtimeSinceStartup - _start;

        /// <summary>0 à sa place dans le pool, 1 au centre.</summary>
        public float Open => Map == null ? 0 : Mathf.Clamp01(Mathf.Min(Age / OpenSeconds, (CloseAt + CloseSeconds - Age) / CloseSeconds));

        public void Start(PoolMap map)
        {
            Map = map;
            _start = Time.realtimeSinceStartup;
            _seed++;
        }

        public void Stop() => Map = null;

        /// <param name="from">Carte dans le pool.</param>
        public void Draw(Rect from, Vector2 center, string banner, Color color, string title, string artist, string mapper, string label, Color category, Texture image, MapRating rating)
        {
            float t = Age;
            if (t >= CloseAt + CloseSeconds) Stop();
            if (Map == null || Event.current.type != EventType.Repaint) return;

            // Dépasse un peu sa taille en s'ouvrant, se referme sans rebond.
            float open = t < OpenSeconds ? EmoteView.Pop(t / OpenSeconds) : Mathf.SmoothStep(0, 1, Open);
            float scale = Mathf.LerpUnclamped(from.width / Width, 1, open), height = Mathf.LerpUnclamped(from.height / (from.width / Width), Height, open);
            var at = Vector2.Lerp(from.center, center, Mathf.SmoothStep(0, 1, Open));

            // Dessinée à taille fixe puis agrandie : la police garde en mémoire chaque taille de texte utilisée.
            var matrix = GUI.matrix;
            GUI.matrix = matrix * Matrix4x4.TRS(at, Quaternion.identity, new Vector3(scale, scale, 1));
            DrawSparks(t - BannerAt, height, color);
            var r = new Rect(-Width / 2, -height / 2, Width, height);
            Theme.Halo(r, Theme.Fade(color, 0.9f));
            Theme.Round(r, Color.Lerp(new Color(0.06f, 0.08f, 0.15f), category, 0.22f));
            if (image != null) Theme.Picture(r, image);
            Theme.Round(r, new Color(0.02f, 0.025f, 0.06f, 0.5f));

            float reveal = Mathf.SmoothStep(0, 1, Mathf.Min((t - BannerAt) / BannerSeconds, (CloseAt - t) / 0.2f));
            if (reveal > 0)
            {
                var band = new Rect(-Width / 2 * reveal, r.y + 34, Width * reveal, BannerHeight);
                Theme.Fill(band, color);
                // Le texte attend que le bandeau puisse le contenir : sinon il serait raccourci avec « … ».
                if (reveal > 0.98f) Theme.Label(band, banner, 50, new Color(0.06f, 0.07f, 0.12f), true, TextAnchor.MiddleCenter);
            }

            float bottom = r.yMax - 34;
            const float tag = 120;
            float text = Width - 80 - (label.Length > 0 ? tag + 24 : 0);
            bool both = artist.Length > 0 && mapper.Length > 0;
            Theme.Label(new Rect(r.x + 40, bottom - (both ? 132 : 104), text, 58), title, Theme.SizeToFit(title, text, 44, 32, true), Color.white, true);
            if (both) Theme.Label(new Rect(r.x + 40, bottom - 74, text, 34), artist, 26, Theme.Text);
            else if (mapper.Length == 0) mapper = artist;
            float x = r.x + 40;
            if (mapper.Length > 0)
            {
                float width = Mathf.Min(Theme.TextWidth(mapper, 26) + 1, text - 110);
                Theme.Label(new Rect(x, bottom - 40, width, 36), mapper, 26, Theme.Text);
                x += width + 28;
            }
            Theme.Rating(new Rect(x, bottom - 40, 110, 36), rating, 26);
            if (label.Length > 0)
            {
                var box = new Rect(r.xMax - 40 - tag, bottom - 66, tag, 60);
                Theme.Round(box, category);
                Theme.Label(box, label, 34, Color.white, true, TextAnchor.MiddleCenter);
            }
            for (int i = 0; i < 4; i++) Theme.Outline(new Rect(r.x + i, r.y + i, r.width - 2 * i, r.height - 2 * i), color);
            GUI.matrix = matrix;
        }

        /// <summary>Éclats qui partent des bords. Ils rapetissent au lieu de devenir transparents.</summary>
        private void DrawSparks(float t, float height, Color color)
        {
            const float life = 0.9f;
            if (t <= 0 || t >= life) return;
            float p = t / life, distance = 1 - (1 - p) * (1 - p);
            for (int i = 0; i < Sparks; i++)
            {
                float angle = (i + EmoteView.Noise(_seed, i)) * 2 * Mathf.PI / Sparks, reach = 60 + 150 * EmoteView.Noise(_seed, i + 100);
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                // Point de départ sur le bord de la carte, dans cette direction.
                float edge = Mathf.Min(Width / 2 / Mathf.Max(0.001f, Mathf.Abs(direction.x)), height / 2 / Mathf.Max(0.001f, Mathf.Abs(direction.y)));
                var at = direction * (edge - 10 + reach * distance);
                float size = (12 + 16 * EmoteView.Noise(_seed, i + 200)) * (1 - p);
                Theme.Disc(new Rect(at.x - size / 2, at.y - size / 2, size, size), i % 3 == 0 ? Color.white : i % 3 == 1 ? color : Theme.Gold);
            }
        }
    }
}
