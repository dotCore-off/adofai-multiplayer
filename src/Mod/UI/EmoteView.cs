using System;
using System.Collections.Generic;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>
    /// Emotes envoyées par les spectateurs sur l'écran d'un joueur. Chacune a sa mise en scène, calculée seulement à partir de
    /// son âge : rien à mettre à jour d'une image à l'autre. Les sprites ne débordent pas sur l'écran voisin.
    /// </summary>
    internal sealed class EmoteView
    {
        private const int MaxActive = 24;
        private const float BarCell = 44;

        private static readonly string[] Tips =
        {
            "Clown", "Skulls", "Laugh", "Turtle: way too slow", "Chicken", "Throw tomatoes", "Salt", "Trash can", "Slow clap", "Boring", "Makes me sick"
        };
        private static readonly float[] Durations = { 2.8f, 3.4f, 3.4f, 5f, 3f, 3.6f, 3.2f, 3f, 3.4f, 3.6f, 3.8f };
        public static int Count => Tips.Length;
        private static readonly Color Juice = new Color(0.85f, 0.12f, 0.1f);
        private static readonly Color[] Bile = { new Color(0.42f, 0.7f, 0.25f), new Color(0.55f, 0.79f, 0.3f), new Color(0.31f, 0.6f, 0.25f) };

        private sealed class Active
        {
            public int PlayerId;
            public Emote Emote;
            public float Start;
            public int Seed;
        }

        private readonly Session _session;
        private readonly List<Active> _active = new List<Active>();
        private static readonly string[] Names = Array.ConvertAll((Emote[])Enum.GetValues(typeof(Emote)), e => e.ToString().ToLowerInvariant());
        private int _seed;

        public EmoteView(Session session)
        {
            _session = session;
            session.EmoteReceived += m =>
            {
                if ((int)m.Emote < 0 || (int)m.Emote >= Tips.Length) return;
                if (_active.Count >= MaxActive) _active.RemoveAt(0);
                _active.Add(new Active { PlayerId = m.PlayerId, Emote = m.Emote, Start = Time.realtimeSinceStartup, Seed = ++_seed });
            };
            session.RoomChanged += () =>
            {
                if (session.Room == null) _active.Clear();
            };
        }

        private static Texture2D TextureOf(Emote emote) => Sprites.Get(Names[(int)emote]);

        // ---- Envoi ----

        /// <summary>Touche qui envoie cette emote : 1 à 0, puis V.</summary>
        private static string KeyOf(int emote) => emote < 10 ? ((emote + 1) % 10).ToString() : "V";

        public static float BarWidth(float available) => Mathf.Min(BarCell, available / Tips.Length) * Tips.Length;

        /// <summary>Rangée d'emotes à envoyer au joueur. Les touches 1 à 0 et V font la même chose quand <paramref name="keys"/> est vrai.</summary>
        public void DrawBar(Rect r, int playerId, bool keys)
        {
            Theme.Round(r, Theme.Fade(Theme.Panel, 0.88f));
            Theme.Outline(r, new Color(1, 1, 1, 0.18f));
            float cell = r.width / Tips.Length;
            for (int i = 0; i < Tips.Length; i++)
            {
                var slot = new Rect(r.x + i * cell, r.y, cell, r.height);
                bool hover = slot.Contains(Event.current.mousePosition);
                float size = Mathf.Min(cell, r.height) * (hover ? 0.92f : 0.72f);
                if (Event.current.type == EventType.Repaint)
                    GUI.DrawTexture(new Rect(slot.center.x - size / 2, slot.center.y - size / 2, size, size), TextureOf((Emote)i));
                Theme.Tip(slot, keys ? Tips[i] + "  ·  key " + KeyOf(i) : Tips[i]);
                if (Theme.Clicked(slot)) Send(playerId, i);
            }
            if (keys) HandleKeys(playerId);
        }

        /// <summary>Toutes les emotes sur deux lignes. Renvoie celle qui vient d'être cliquée, ou -1.</summary>
        public int DrawPicker(Rect r)
        {
            Theme.Round(r, Theme.Well);
            int columns = (Tips.Length + 1) / 2;
            float cell = r.width / columns, height = r.height / 2, size = Mathf.Min(cell, height) * 0.8f;
            for (int i = 0; i < Tips.Length; i++)
            {
                var slot = new Rect(r.x + i % columns * cell, r.y + i / columns * height, cell, height);
                if (Event.current.type == EventType.Repaint)
                {
                    if (slot.Contains(Event.current.mousePosition)) Theme.Round(slot, Theme.Hover);
                    GUI.DrawTexture(new Rect(slot.center.x - size / 2, slot.center.y - size / 2, size, size), TextureOf((Emote)i));
                }
                Theme.Tip(slot, Tips[i]);
                if (Theme.Clicked(slot)) return i;
            }
            return -1;
        }

        public void HandleKeys(int playerId)
        {
            var e = Event.current;
            if (e.type != EventType.KeyDown || GUIUtility.keyboardControl != 0) return;
            int key = e.keyCode >= KeyCode.Alpha0 && e.keyCode <= KeyCode.Alpha9 ? e.keyCode - KeyCode.Alpha0
                : e.keyCode >= KeyCode.Keypad0 && e.keyCode <= KeyCode.Keypad9 ? e.keyCode - KeyCode.Keypad0 : -1;
            if (key < 0 && e.keyCode != KeyCode.V) return;
            Send(playerId, key < 0 ? (int)Emote.Vomit : (key + 9) % 10);
            e.Use();
        }

        private void Send(int playerId, int emote) => _session.Send(new SendEmote { PlayerId = playerId, Emote = (Emote)emote });

        // ---- Affichage ----

        /// <summary>Joue les emotes reçues par ce joueur dans le rectangle de son écran.</summary>
        public void Draw(Rect screen, int playerId)
        {
            if (Event.current.type != EventType.Repaint || _active.Count == 0) return;
            float now = Time.realtimeSinceStartup;
            _active.RemoveAll(a => now - a.Start > Durations[(int)a.Emote]);
            foreach (var a in _active)
                if (a.PlayerId == playerId) Play(screen, a, now - a.Start);
        }

        private void Play(Rect r, Active a, float t)
        {
            var texture = TextureOf(a.Emote);
            float duration = Durations[(int)a.Emote], fade = Mathf.Clamp01((duration - t) / 0.35f), h = r.height;
            switch (a.Emote)
            {
                case Emote.Clown:
                {
                    // Surgit au premier plan, puis dodeline.
                    float size = h * 0.62f * Pop(t / 0.35f);
                    Sprite(r, texture, r.center, size, Mathf.Sin(t * 7) * 14 * Mathf.Clamp01(t * 2), fade);
                    break;
                }
                case Emote.Skull:
                    for (int i = 0; i < 14; i++)
                    {
                        float local = t - Noise(a.Seed, i) * 1.4f, size = h * (0.12f + 0.1f * Noise(a.Seed, i + 50));
                        if (local < 0) continue;
                        float y = r.y + h * (0.25f * local + 0.45f * local * local), x = r.x + r.width * (0.05f + 0.9f * Noise(a.Seed, i + 100));
                        Sprite(r, texture, new Vector2(x, y), size, local * (Noise(a.Seed, i + 150) - 0.5f) * 500, fade);
                    }
                    break;
                case Emote.Laugh:
                    for (int i = 0; i < 14; i++)
                    {
                        float local = t - Noise(a.Seed, i) * 1.4f, size = h * (0.13f + 0.1f * Noise(a.Seed, i + 50));
                        if (local < 0) continue;
                        float x = r.x + r.width * (0.08f + 0.84f * Noise(a.Seed, i + 100)) + Mathf.Sin(local * 4 + i) * h * 0.05f;
                        Sprite(r, texture, new Vector2(x, r.yMax - h * 0.55f * local), size, Mathf.Sin(local * 9 + i) * 18, fade);
                    }
                    break;
                case Emote.Turtle:
                {
                    // Traverse tout l'écran, très lentement. L'image regarde vers la gauche.
                    float size = h * 0.34f, x = Mathf.Lerp(r.xMax + size / 2, r.x - size / 2, t / duration);
                    Sprite(r, texture, new Vector2(x, r.y + h * 0.6f + Mathf.Abs(Mathf.Sin(t * 5)) * h * 0.02f), size, 0, 1);
                    break;
                }
                case Emote.Chicken:
                    for (int i = 0; i < 3; i++)
                    {
                        // Trois poules à la file, en sautillant.
                        float size = h * 0.26f, x = Mathf.Lerp(r.xMax + size / 2, r.x - size * 3.6f, t / duration) + i * size * 1.3f;
                        Sprite(r, texture, new Vector2(x, r.y + h * (0.62f - 0.2f * Mathf.Abs(Mathf.Sin(t * 8 + i * 0.8f)))), size, 0, 1);
                    }
                    break;
                case Emote.Tomato:
                    for (int i = 0; i < 5; i++) ThrowTomato(r, texture, a.Seed, i, t - i * 0.28f, fade);
                    break;
                case Emote.Salt:
                {
                    var shaker = new Vector2(r.center.x + Mathf.Sin(t * 16) * h * 0.05f, r.y + h * 0.24f + Mathf.Abs(Mathf.Sin(t * 16)) * h * 0.03f);
                    for (int i = 0; i < 60; i++)
                    {
                        float local = t - 0.25f - i * 0.04f;
                        if (local < 0) continue;
                        var at = new Vector2(r.center.x + (Noise(a.Seed, i) - 0.5f) * h * (0.3f + 0.5f * local), r.y + h * (0.4f + 0.3f * local + 0.5f * local * local));
                        float size = h * (0.012f + 0.012f * Noise(a.Seed, i + 80));
                        if (Inside(r, at, size)) Theme.Disc(new Rect(at.x - size / 2, at.y - size / 2, size, size), new Color(1, 1, 1, 0.95f * fade));
                    }
                    Sprite(r, texture, shaker, h * 0.38f * Pop(t / 0.25f), 180 + Mathf.Sin(t * 16) * 14, fade);
                    break;
                }
                case Emote.Trash:
                {
                    // Tombe, rebondit, puis repart en fondu.
                    float size = h * 0.66f;
                    Sprite(r, texture, new Vector2(r.center.x, r.y + h * 0.5f - Bounce(t / 0.9f) * (h * 0.5f + size / 2)), size, 0, fade);
                    break;
                }
                case Emote.Clap:
                {
                    const float beat = 0.95f;
                    int claps = Mathf.Min(3, Mathf.FloorToInt(t / beat) + 1);
                    float since = t - (claps - 1) * beat, punch = Mathf.Exp(-since * 7);
                    var center = new Vector2(r.center.x, r.y + h * 0.42f);
                    Sprite(r, texture, center, h * 0.46f * Mathf.Min(1, t * 6) * (1 + 0.16f * punch), -10 * punch, fade);
                    for (int i = 0; i < claps; i++)
                        Theme.Label(new Rect(r.center.x + (i - 1.5f) * h * 0.32f, r.y + h * 0.7f, h * 0.32f, h * 0.12f), "clap.", Mathf.Max(12, Mathf.RoundToInt(h * 0.08f)),
                            new Color(1, 1, 1, fade), true, TextAnchor.MiddleCenter);
                    break;
                }
                case Emote.Yawn:
                {
                    float size = h * 0.5f * Pop(t / 0.4f);
                    Sprite(r, texture, r.center, size, Mathf.Sin(t * 1.8f) * 12, fade);
                    for (int i = 0; i < 4; i++)
                    {
                        float local = (t - 0.4f - i * 0.6f) / 1.6f;
                        if (local < 0 || local > 1) continue;
                        // Taille fixe par lettre : la police garde en mémoire chaque taille utilisée.
                        int letter = Mathf.Max(12, Mathf.RoundToInt(h * (i % 2 == 0 ? 0.09f : 0.13f)));
                        var at = new Vector2(r.center.x + h * (0.24f + 0.12f * local + 0.02f * Mathf.Sin(local * 9)), r.center.y - h * (0.12f + 0.3f * local));
                        Theme.Label(new Rect(at.x - letter, at.y - letter, letter * 2, letter * 2), "Z", letter, new Color(1, 1, 1, (1 - local) * fade), true, TextAnchor.MiddleCenter);
                    }
                    break;
                }
                case Emote.Vomit: Vomit(r, texture, a.Seed, t, fade); break;
            }
        }

        /// <summary>Verdit, gonfle, puis arrose l'écran : le jet retombe, et quelques éclaboussures coulent sur la vitre.</summary>
        private static void Vomit(Rect r, Texture texture, int seed, float t, float fade)
        {
            const float burst = 0.95f, jet = 1.7f, flight = 0.28f;
            float h = r.height, size = h * 0.42f, since = t - burst;
            bool spraying = since >= 0 && since < jet;
            // Se balance en vomissant : le jet balaie l'écran.
            float Sway(float at) => Mathf.Sin(at * 5) * Mathf.Clamp01(at * 4);
            var center = new Vector2(r.center.x, r.y + h * 0.3f);
            if (since < 0)
            {
                // Haut-le-cœur de plus en plus fort.
                float nausea = Mathf.Clamp01(t / burst);
                center.x += Mathf.Sin(t * 34) * h * 0.012f * nausea;
                Sprite(r, Sprites.Get("sick"), center, size * Pop(t / 0.3f) * (1 + 0.14f * nausea * nausea), Mathf.Sin(t * 9) * 8 * nausea, 1);
                return;
            }
            for (int i = 0; i < 7; i++)
            {
                float start = 0.1f + i * 0.22f, local = since - start;
                if (local < 0) continue;
                var target = new Vector2(r.x + r.width * (0.16f + 0.68f * (i % 2 * 0.5f + 0.5f * Noise(seed, i))), r.y + h * (0.2f + 0.46f * Noise(seed, i + 10)));
                var color = Theme.Fade(Bile[i % Bile.Length], fade);
                float diameter = h * (0.12f + 0.07f * Noise(seed, i + 20));
                if (local >= flight)
                {
                    Splash(r, target, diameter, color, seed, i, local - flight);
                    continue;
                }
                // Grossit en s'approchant de la vitre.
                float p = local / flight;
                var from = center + new Vector2(Sway(since - local) * h * 0.05f, size * 0.24f);
                Blob(r, Vector2.Lerp(from, target, p) - new Vector2(0, Mathf.Sin(p * Mathf.PI) * h * 0.06f), diameter * (0.25f + 0.5f * p), color);
            }
            for (int i = 0; i < 120; i++)
            {
                float start = i * jet / 120, local = since - start;
                if (local < 0) break;
                float angle = Sway(start) * 0.5f + (Noise(seed, i + 300) - 0.5f) * 0.5f, speed = h * (0.35f + 0.25f * Noise(seed, i + 400));
                var at = center + new Vector2(Sway(start) * h * 0.05f + (Noise(seed, i + 600) - 0.5f) * size * 0.3f + Mathf.Sin(angle) * speed * local, size * 0.24f + Mathf.Cos(angle) * speed * local + h * 0.9f * local * local);
                float diameter = h * (0.045f + 0.055f * Noise(seed, i + 500)) * (1 + local * 0.8f);
                Blob(r, at, diameter, Theme.Fade(Bile[i % Bile.Length], fade));
            }
            // Vidé : il rapetisse un peu et se redresse.
            float shake = spraying ? Mathf.Sin(t * 45) * h * 0.008f : 0, recoil = spraying ? 1.14f : Mathf.Lerp(1.14f, 0.96f, (since - jet) / 0.2f);
            float turn = spraying ? Sway(since) : Sway(jet) * Mathf.Clamp01(1 - (since - jet) / 0.3f);
            Sprite(r, texture, center + new Vector2(turn * h * 0.03f + shake, 0), size * recoil, -turn * 12, fade);
        }

        /// <summary>Volée de tomates sur toute une zone, sans passer par une emote.</summary>
        public void Pelt(Rect r, int seed, int count, float t, float fade)
        {
            var texture = TextureOf(Emote.Tomato);
            for (int i = 0; i < count; i++) ThrowTomato(r, texture, seed, i, t - i * 0.2f, fade);
        }

        /// <summary>Vole depuis le bas de l'écran, puis s'écrase en laissant une tache qui coule.</summary>
        private static void ThrowTomato(Rect r, Texture texture, int seed, int i, float t, float fade)
        {
            if (t < 0) return;
            const float flight = 0.32f;
            float h = r.height, size = h * 0.2f;
            var target = new Vector2(r.x + r.width * (0.2f + 0.6f * Noise(seed, i)), r.y + h * (0.22f + 0.4f * Noise(seed, i + 10)));
            if (t < flight)
            {
                float p = t / flight;
                var from = new Vector2(r.center.x + (Noise(seed, i + 20) - 0.5f) * r.width * 0.5f, r.yMax - size / 2);
                var at = Vector2.Lerp(from, target, p) - new Vector2(0, Mathf.Sin(p * Mathf.PI) * h * 0.08f);
                Sprite(r, texture, at, size * (1.5f - 0.5f * p), p * 540, 1);
                return;
            }
            Splash(r, target, size, Theme.Fade(Juice, fade), seed, i, t - flight);
        }

        private static void Blob(Rect clip, Vector2 at, float diameter, Color color)
        {
            if (Inside(clip, at, diameter)) Theme.Disc(new Rect(at.x - diameter / 2, at.y - diameter / 2, diameter, diameter), color);
        }

        /// <summary>Tache qui s'étale d'un coup, puis coule.</summary>
        private static void Splash(Rect r, Vector2 target, float size, Color color, int seed, int i, float t)
        {
            float spread = Mathf.Min(1, t / 0.08f), drip = Mathf.Min(r.height * 0.3f, t * r.height * 0.1f);
            Blob(r, target, size * 0.95f * spread, color);
            for (int k = 0; k < 8; k++)
            {
                float angle = (k + Noise(seed, i * 8 + k + 30)) * Mathf.PI / 4, distance = size * (0.45f + 0.35f * Noise(seed, i * 8 + k + 100)) * spread;
                Blob(r, target + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance, size * (0.14f + 0.22f * Noise(seed, i * 8 + k + 200)), color);
            }
            for (int k = -1; k <= 1; k++)
            {
                float width = size * 0.11f, x = target.x + k * size * 0.26f, length = drip * (k == 0 ? 1 : 0.6f);
                float bottom = Mathf.Min(target.y + size * 0.3f + length, r.yMax - width);
                if (bottom <= target.y) continue;
                Theme.Fill(new Rect(x - width / 2, target.y, width, bottom - target.y), color);
                Blob(r, new Vector2(x, bottom), width * 1.5f, color);
            }
        }

        // ---- Outils ----

        /// <summary>Grandit, dépasse un peu sa taille, puis s'y pose.</summary>
        internal static float Pop(float p)
        {
            p = Mathf.Clamp01(p) - 1;
            return 1 + 2.7f * p * p * p + 1.7f * p * p;
        }

        /// <summary>De 1 (en haut) à 0 (posé), avec deux rebonds.</summary>
        private static float Bounce(float p)
        {
            if (p >= 1) return 0;
            if (p < 0.5f) return 1 - 4 * p * p;
            if (p < 0.82f) return 0.14f * (1 - Square((p - 0.66f) / 0.16f));
            return 0.04f * (1 - Square((p - 0.91f) / 0.09f));
        }

        private static float Square(float x) => x * x;

        internal static float Noise(int seed, int i) => Mathf.Repeat(Mathf.Sin(seed * 12.9898f + i * 78.233f) * 43758.547f, 1);

        private static bool Inside(Rect r, Vector2 center, float size) =>
            center.x - size / 2 >= r.x && center.x + size / 2 <= r.xMax && center.y - size / 2 >= r.y && center.y + size / 2 <= r.yMax;

        /// <summary>Droit, le sprite est coupé net au bord de l'écran ; incliné, il s'efface en s'en approchant.</summary>
        private static void Sprite(Rect clip, Texture texture, Vector2 center, float size, float angle, float alpha)
        {
            if (size < 1 || alpha <= 0) return;
            var r = new Rect(center.x - size / 2, center.y - size / 2, size, size);
            var color = GUI.color;
            if (Mathf.Abs(angle) < 0.01f)
            {
                float left = Mathf.Max(r.x, clip.x), right = Mathf.Min(r.xMax, clip.xMax), top = Mathf.Max(r.y, clip.y), bottom = Mathf.Min(r.yMax, clip.yMax);
                if (right <= left || bottom <= top) return;
                GUI.color = new Color(1, 1, 1, alpha);
                // Les coordonnées de texture partent du bas.
                var part = new Rect((left - r.x) / size, (r.yMax - bottom) / size, (right - left) / size, (bottom - top) / size);
                GUI.DrawTextureWithTexCoords(Rect.MinMaxRect(left, top, right, bottom), texture, part);
                GUI.color = color;
                return;
            }
            float edge = Mathf.Min(Mathf.Min(center.x - clip.x, clip.xMax - center.x), Mathf.Min(center.y - clip.y, clip.yMax - center.y));
            alpha *= Mathf.Clamp01((edge - size * 0.2f) / (size * 0.3f));
            if (alpha <= 0) return;
            var matrix = GUI.matrix;
            GUI.matrix = matrix * Matrix4x4.Translate(center) * Matrix4x4.Rotate(Quaternion.Euler(0, 0, angle)) * Matrix4x4.Translate(-center);
            GUI.color = new Color(1, 1, 1, alpha);
            GUI.DrawTexture(r, texture);
            GUI.color = color;
            GUI.matrix = matrix;
        }
    }
}
