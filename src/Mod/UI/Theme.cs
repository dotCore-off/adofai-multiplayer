using System.Collections.Generic;
using System.Globalization;
using TournoiDelom.Game;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>
    /// Interface building blocks drawn with IMGUI, in a virtual space 1080 high. Rich text is off everywhere: a player name can't inject tags.
    /// </summary>
    internal static class Theme
    {
        public const float Height = 1080f;

        public static readonly Color Backdrop = Hex(0x0B0E1A, 0.94f);
        public static readonly Color Panel = Hex(0x161B2E);
        public static readonly Color PanelLight = Hex(0x212842);
        /// <summary>Glass of the panels: the blurred background shows through.</summary>
        private static readonly Color Pane = Hex(0x141A30);
        /// <summary>Hollow in a panel: list lines, fields, choices.</summary>
        public static readonly Color Well = Hex(0x070A16, 0.5f);
        public static readonly Color Hover = Hex(0x4A5788, 0.45f);
        public static readonly Color Line = Hex(0x323B5C);
        public static readonly Color Text = Hex(0xF2F4FB);
        public static readonly Color Muted = Hex(0x98A2C4);
        public static readonly Color Fire = Hex(0xFF5B3A);
        public static readonly Color Ice = Hex(0x3DB8FF);
        public static readonly Color Good = Hex(0x57E389);
        public static readonly Color Warn = Hex(0xFFC145);
        public static readonly Color Bad = Hex(0xFF5C6C);
        public static readonly Color Gold = Hex(0xFFD75E);

        /// <summary>Chroma key green, found nowhere else in the interface.</summary>
        public static readonly Color Chroma = new Color(0, 1, 0);
        /// <summary>On green: opaque panels and no glow, as any green showing through would make holes in the picture.</summary>
        public static bool Solid { get; set; }
        /// <summary>On green: blurred picture used as the background of every panel, or null for a plain color.</summary>
        public static Texture Behind { get; set; }
        /// <summary>Share of the panel color over this picture, so that text stays readable even on a very bright one.</summary>
        private const float PaneOverPicture = 0.78f;
        /// <summary>On green: opaque areas of the current scene, without those inside another. A fade must stay within them.</summary>
        public static readonly List<Rect> OpaqueAreas = new List<Rect>();

        public static void MarkOpaque(Rect r)
        {
            if (!Solid || Event.current.type != EventType.Repaint) return;
            foreach (var o in OpaqueAreas)
                if (r.x >= o.x - 0.5f && r.y >= o.y - 0.5f && r.xMax <= o.xMax + 0.5f && r.yMax <= o.yMax + 0.5f) return;
            OpaqueAreas.Add(r);
        }

        public static Color Of(Protocol.Team team) => team == Protocol.Team.Red ? Fire : team == Protocol.Team.Blue ? Ice : Text;

        private static readonly Dictionary<(int, bool, TextAnchor), GUIStyle> Labels = new Dictionary<(int, bool, TextAnchor), GUIStyle>();
        private static GUIStyle _round, _outline, _halo, _fieldText, _paragraph;
        private static readonly GUIContent Measured = new GUIContent();
        private static Font _font;
        private static Texture2D _disc, _glow;
        private static string _tip;

        public static float Width { get; private set; }
        private static float _scale = 1;

        /// <summary>
        /// Segoe UI keeps more room above letters than below: centered by its line, a text looks too low. Gap between the middle of the line and that
        /// of capitals, in whole pixels to stay sharp.
        /// </summary>
        private static float Lift(int size) => Mathf.Round(size * 0.064f * _scale) / _scale;

        private static Color Hex(int rgb, float a = 1f) =>
            new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, a);

        /// <summary>To call at the start of every OnGUI.</summary>
        public static void Begin()
        {
            float scale = Screen.height / Height;
            Width = Screen.width / scale;
            _scale = scale;
            if (_fieldText != null) _fieldText.contentOffset = new Vector2(0, -Lift(_fieldText.fontSize));
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            GUI.color = Color.white;
            if (Event.current.type == EventType.Repaint) _tip = null;
            if (_round != null && _round.normal.background != null) return;

            Labels.Clear();
            _font = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Malgun Gothic", "Yu Gothic UI", "Microsoft YaHei UI" }, 24);
            Object.DontDestroyOnLoad(_font);
            _round = new GUIStyle { border = new RectOffset(12, 12, 12, 12) };
            _round.normal.background = RoundedTexture(32, 10f);
            _outline = new GUIStyle { border = new RectOffset(12, 12, 12, 12) };
            _outline.normal.background = OutlineTexture(32, 10f, 1.5f);
            _halo = new GUIStyle { border = new RectOffset(44, 44, 44, 44) };
            _halo.normal.background = HaloTexture(96, 10f);
            _fieldText = new GUIStyle
            {
                font = _font, fontSize = 24, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip,
                padding = new RectOffset(16, 16, 0, 0)
            };
            _paragraph = new GUIStyle { font = _font, fontSize = 20, wordWrap = true, richText = false, alignment = TextAnchor.UpperLeft };
            _paragraph.normal.textColor = Color.white;
            _fieldText.normal.textColor = _fieldText.focused.textColor = _fieldText.hover.textColor = _fieldText.active.textColor = Text;
        }

        private static Texture2D RoundedTexture(int size, float radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0, radius - (x + 0.5f), x + 0.5f - (size - radius));
                    float dy = Mathf.Max(0, radius - (y + 0.5f), y + 0.5f - (size - radius));
                    float alpha = Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    tex.SetPixel(x, y, new Color(1, 1, 1, alpha));
                }
            tex.Apply();
            return tex;
        }

        private static Texture2D Generate(int size, TextureFormat format, System.Func<float, float, float> alpha, bool mipmaps = false)
        {
            var tex = new Texture2D(size, size, format, mipmaps) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++) tex.SetPixel(x, y, new Color(1, 1, 1, alpha(x + 0.5f, y + 0.5f)));
            tex.Apply();
            return tex;
        }

        /// <summary>Distance to the edge of a centered rounded rectangle, negative inside.</summary>
        private static float EdgeDistance(float x, float y, float size, float inset, float radius)
        {
            float half = size / 2 - inset - radius;
            float dx = Mathf.Abs(x - size / 2) - half, dy = Mathf.Abs(y - size / 2) - half;
            return new Vector2(Mathf.Max(dx, 0), Mathf.Max(dy, 0)).magnitude + Mathf.Min(Mathf.Max(dx, dy), 0) - radius;
        }

        private static Texture2D OutlineTexture(int size, float radius, float thickness) => Generate(size, TextureFormat.RGBA32, (x, y) =>
        {
            float d = EdgeDistance(x, y, size, 0, radius);
            return Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + thickness + 0.5f);
        });

        /// <summary>Glow around a rounded rectangle, empty inside so as not to tint a translucent panel.</summary>
        private static Texture2D HaloTexture(int size, float radius) => Generate(size, TextureFormat.RGBA32, (x, y) =>
        {
            float d = EdgeDistance(x, y, size, HaloSize, radius), fade = Mathf.Clamp01(1 - d / HaloSize);
            return fade * fade * Mathf.Clamp01(d + 1f);
        });

        // ---- Shapes ----

        private const float HaloSize = 32f;

        private static void DrawStyle(GUIStyle style, Rect r, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            GUI.color = color * old;
            style.Draw(r, GUIContent.none, false, false, false, false);
            GUI.color = old;
        }

        public static Color Fade(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        /// <summary>Glow spilling around the rectangle.</summary>
        public static void Halo(Rect r, Color color)
        {
            if (!Solid) DrawStyle(_halo, new Rect(r.x - HaloSize, r.y - HaloSize, r.width + 2 * HaloSize, r.height + 2 * HaloSize), color);
        }

        public static void Outline(Rect r, Color color) => DrawStyle(_outline, r, color);

        /// <summary>Glass panel: soft shadow, translucent background and light border.</summary>
        /// <param name="opacity">Higher when the panel lies on a sharp picture.</param>
        public static void Glass(Rect r, float opacity = 0.62f)
        {
            MarkOpaque(r);
            Halo(r, new Color(0, 0, 0, 0.4f));
            bool picture = Solid && Behind != null;
            if (picture) Picture(r, Behind);
            Round(r, Fade(Pane, picture ? PaneOverPicture : Solid ? 1 : opacity));
            Outline(r, new Color(0.72f, 0.8f, 1f, 0.16f));
        }

        /// <summary>Picture with rounded corners, cropped to fill the rectangle.</summary>
        public static void Picture(Rect r, Texture image)
        {
            if (Event.current.type == EventType.Repaint) GUI.DrawTexture(r, image, ScaleMode.ScaleAndCrop, true, 0, Color.white, 0, 10);
        }

        /// <summary>Map picture as the background of a panel, darkened so that text stays readable.</summary>
        public static void Cover(Rect r, Texture image)
        {
            if (image == null) return;
            Picture(r, image);
            Round(r, new Color(0.03f, 0.04f, 0.08f, 0.7f));
            Outline(r, new Color(1, 1, 1, 0.2f));
        }

        /// <summary>Large round glow, for backgrounds.</summary>
        /// <param name="inside">Stays within the opaque panel that holds it: allowed even on green.</param>
        public static void Glow(Vector2 center, float radius, Color color, bool inside = false)
        {
            if (Event.current.type != EventType.Repaint || (Solid && !inside)) return;
            // Half floats: 256 levels would show rings once stretched.
            if (_glow == null) _glow = Generate(128, TextureFormat.RGBAHalf, (x, y) =>
            {
                float fade = Mathf.Clamp01(1 - new Vector2(x - 64, y - 64).magnitude / 63);
                return fade * fade * (3 - 2 * fade);
            });
            var old = GUI.color;
            GUI.color = color * old;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2, radius * 2), _glow);
            GUI.color = old;
        }

        public static void Fill(Rect r, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            GUI.color = color * old;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        public static void Round(Rect r, Color color) => DrawStyle(_round, r, color);

        public static void Disc(Rect r, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (_disc == null) _disc = RoundedTexture(128, 64f);
            var old = GUI.color;
            GUI.color = color * old;
            GUI.DrawTexture(r, _disc);
            GUI.color = old;
        }

        /// <summary>Rectangle with round ends, even very thin.</summary>
        public static void Pill(Rect r, Color color)
        {
            if (Event.current.type == EventType.Repaint)
                GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color * GUI.color, 0, Mathf.Min(r.width, r.height) / 2);
        }

        public static void Bar(Rect r, float value, Color color)
        {
            Fill(r, Line);
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value), r.height), color);
        }

        /// <summary>Square outline, drawn inwards. Not smoothed: on green, blended edges would be keyed out.</summary>
        public static void Frame(Rect r, float thickness, Color color)
        {
            Fill(new Rect(r.x, r.y, r.width, thickness), color);
            Fill(new Rect(r.x, r.yMax - thickness, r.width, thickness), color);
            Fill(new Rect(r.x, r.y + thickness, thickness, r.height - 2 * thickness), color);
            Fill(new Rect(r.xMax - thickness, r.y + thickness, thickness, r.height - 2 * thickness), color);
        }

        // ---- Icons ----

        public enum Symbol { Up, Down, Left, Right, Cross, Star, Copy, Check, Crown, Sound, Muted, Gear, Play, Eye, Dice, Leave }

        private static readonly Texture2D[] Icons = new Texture2D[16];

        public static void Icon(Rect r, Symbol symbol, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            ref var icon = ref Icons[(int)symbol];
            if (icon == null)
            {
                // Drawn large, with mipmaps: sharp at any size.
                icon = Generate(64, TextureFormat.RGBA32, (x, y) => Mathf.Clamp01(0.5f - IconDistance(symbol, x, y)), mipmaps: true);
                icon.filterMode = FilterMode.Trilinear;
            }
            var old = GUI.color;
            GUI.color = color * old;
            GUI.DrawTexture(r, icon);
            GUI.color = old;
        }

        /// <summary>Distance to the edge of the drawing, on a grid of 64 with y pointing up. Negative inside.</summary>
        private static float IconDistance(Symbol symbol, float x, float y)
        {
            float Segment(float ax, float ay, float bx, float by)
            {
                Vector2 p = new Vector2(x - ax, y - ay), d = new Vector2(bx - ax, by - ay);
                return (p - d * Mathf.Clamp01(Vector2.Dot(p, d) / d.sqrMagnitude)).magnitude - 4.5f;
            }
            float Box(float cx, float cy, float hx, float hy)
            {
                const float radius = 6;
                float dx = Mathf.Abs(x - cx) - hx + radius, dy = Mathf.Abs(y - cy) - hy + radius;
                return new Vector2(Mathf.Max(dx, 0), Mathf.Max(dy, 0)).magnitude + Mathf.Min(Mathf.Max(dx, dy), 0) - radius;
            }
            switch (symbol)
            {
                case Symbol.Up: return Mathf.Min(Segment(14, 23, 32, 41), Segment(32, 41, 50, 23));
                case Symbol.Down: return Mathf.Min(Segment(14, 41, 32, 23), Segment(32, 23, 50, 41));
                case Symbol.Left: return Mathf.Min(Segment(41, 14, 23, 32), Segment(23, 32, 41, 50));
                case Symbol.Right: return Mathf.Min(Segment(23, 14, 41, 32), Segment(41, 32, 23, 50));
                case Symbol.Cross: return Mathf.Min(Segment(17, 17, 47, 47), Segment(17, 47, 47, 17));
                case Symbol.Check: return Mathf.Min(Segment(14, 32, 27, 19), Segment(27, 19, 50, 45));
                case Symbol.Copy:
                    // Two sheets: the back one stops before the front one.
                    float front = Box(24, 25, 17, 20), back = Box(40, 39, 17, 20);
                    return Mathf.Min(Mathf.Abs(front + 2.5f) - 2.5f, Mathf.Max(Mathf.Abs(back + 2.5f) - 2.5f, 4 - front));
                case Symbol.Crown:
                    return Mathf.Min(Box(32, 14, 22, 6), Shape(x, y, 10, 25, 7, 48, 21, 37, 32, 55, 43, 37, 57, 48, 54, 25) - 1.5f);
                case Symbol.Sound:
                case Symbol.Muted:
                    float speaker = Shape(x, y, 7, 24, 7, 40, 17, 40, 31, 53, 31, 11, 17, 24) - 1.5f;
                    if (symbol == Symbol.Muted) return Mathf.Min(speaker, Mathf.Min(Segment(42, 24, 57, 40), Segment(42, 40, 57, 24)) + 1.5f);
                    // Two arcs, open by a quarter turn to the right.
                    float away = new Vector2(x - 30, y - 32).magnitude, wedge = (Mathf.Abs(y - 32) - (x - 30)) * 0.7f;
                    return Mathf.Min(speaker, Mathf.Max(Mathf.Min(Mathf.Abs(away - 14), Mathf.Abs(away - 25)) - 3, wedge));
                case Symbol.Gear:
                    // Eight teeth: the plane is folded onto one, facing right.
                    Vector2 from = new Vector2(x - 32, y - 32);
                    float radius = from.magnitude, turn = Mathf.PI / 4, angle = Mathf.Atan2(from.y, from.x);
                    angle -= turn * Mathf.Round(angle / turn);
                    float along = radius * Mathf.Cos(angle), across = Mathf.Abs(radius * Mathf.Sin(angle));
                    // Narrower at the tip than at the base.
                    float tooth = Mathf.Max(along - 29, (across - 6.5f + (along - 20) * 0.22f) * 0.98f, 14 - along);
                    return Mathf.Max(Mathf.Min(radius - 21.5f, tooth), 9.5f - radius);
                case Symbol.Play: return Shape(x, y, 19, 11, 19, 53, 53, 32) - 2;
                case Symbol.Eye:
                    // Two arcs that cross at the corners, around the pupil.
                    float lens = Mathf.Max(new Vector2(x - 32, y - 17).magnitude, new Vector2(x - 32, y - 47).magnitude) - 33;
                    return Mathf.Min(Mathf.Abs(lens + 2.5f) - 2.5f, new Vector2(x - 32, y - 32).magnitude - 7.5f);
                case Symbol.Dice:
                    // A face with five dots: folded onto a quarter, only two are left.
                    float dx = Mathf.Abs(x - 32), dy = Mathf.Abs(y - 32);
                    return Mathf.Max(Box(32, 32, 26, 26), 5 - Mathf.Min(new Vector2(dx, dy).magnitude, new Vector2(dx - 13.5f, dy - 13.5f).magnitude));
                case Symbol.Leave:
                    // An open door frame, and an arrow going out.
                    float frame = Mathf.Min(Segment(12, 11, 12, 53), Mathf.Min(Segment(12, 11, 31, 11), Segment(12, 53, 31, 53)));
                    return Mathf.Min(frame, Mathf.Min(Segment(27, 32, 54, 32), Mathf.Min(Segment(43, 43, 54, 32), Segment(43, 21, 54, 32))));
                default: return StarDistance(new Vector2(x - 32, y - 29.3f), 29, 0.48f);
            }
        }

        /// <summary>Any polygon, given by its vertices x, y, x, y…</summary>
        private static float Shape(float x, float y, params float[] points)
        {
            var p = new Vector2(x, y);
            float distance = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = points.Length - 2; i < points.Length; j = i, i += 2)
            {
                Vector2 a = new Vector2(points[i], points[i + 1]), b = new Vector2(points[j], points[j + 1]), edge = b - a;
                distance = Mathf.Min(distance, (p - a - edge * Mathf.Clamp01(Vector2.Dot(p - a, edge) / edge.sqrMagnitude)).magnitude);
                if (a.y > y != b.y > y && x < a.x + (y - a.y) / (b.y - a.y) * (b.x - a.x)) inside = !inside;
            }
            return inside ? -distance : distance;
        }

        /// <summary>Five-pointed star: the plane is folded onto half a branch.</summary>
        private static float StarDistance(Vector2 p, float radius, float inner)
        {
            Vector2 a = new Vector2(0.809017f, -0.587785f), b = new Vector2(-a.x, a.y);
            p.x = Mathf.Abs(p.x);
            p -= 2 * Mathf.Max(Vector2.Dot(a, p), 0) * a;
            p -= 2 * Mathf.Max(Vector2.Dot(b, p), 0) * b;
            p.x = Mathf.Abs(p.x);
            p.y -= radius;
            var side = inner * new Vector2(-a.y, a.x) - new Vector2(0, 1);
            float h = Mathf.Clamp(Vector2.Dot(p, side) / side.sqrMagnitude, 0, radius);
            return (p - side * h).magnitude * Mathf.Sign(p.y * side.x - p.x * side.y);
        }

        // ---- Text ----

        private static GUIStyle LabelStyle(int size, bool bold, TextAnchor anchor)
        {
            if (Labels.TryGetValue((size, bold, anchor), out var style)) return style;
            style = new GUIStyle
            {
                font = _font, fontSize = size, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
                alignment = anchor, clipping = TextClipping.Clip, richText = false, wordWrap = false
            };
            style.normal.textColor = Color.white;
            return Labels[(size, bold, anchor)] = style;
        }

        public static void Label(Rect r, string text, int size, Color color, bool bold = false, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
            var style = LabelStyle(size, bold, anchor);
            if (anchor == TextAnchor.MiddleLeft || anchor == TextAnchor.MiddleCenter || anchor == TextAnchor.MiddleRight) r.y -= Lift(size);
            var old = GUI.color;
            GUI.color = color * old;
            style.Draw(r, Fit(text, style, r.width), false, false, false, false);
            GUI.color = old;
        }

        public static float TextWidth(string text, int size, bool bold = false) => Measure(LabelStyle(size, bold, TextAnchor.MiddleLeft), text);

        /// <summary>Largest size, between the two, at which the text fits this width.</summary>
        public static int SizeToFit(string text, float width, int size, int min, bool bold)
        {
            while (size > min && TextWidth(text, size, bold) > width) size -= 2; // few sizes: the font keeps each one in memory
            return size;
        }

        /// <summary>Called hundreds of times per frame: must not allocate.</summary>
        private static float Measure(GUIStyle style, string text)
        {
            Measured.text = text;
            return style.CalcSize(Measured).x;
        }

        /// <summary>Cuts what doesn't fit with "…".</summary>
        private static string Fit(string text, GUIStyle style, float width)
        {
            if (Measure(style, text) <= width + 1) return text;
            int low = 0, high = text.Length;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (Measure(style, text.Substring(0, mid) + "…") <= width) low = mid;
                else high = mid - 1;
            }
            return text.Substring(0, low) + "…";
        }

        public static float ParagraphHeight(string text, float width) => _paragraph.CalcHeight(new GUIContent(text), width);

        /// <summary>Text of size 20 with line breaks.</summary>
        public static void Paragraph(Rect r, string text, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            GUI.color = color * old;
            _paragraph.Draw(r, text, false, false, false, false);
            GUI.color = old;
        }

        // ---- Tooltips ----

        /// <summary>Shows <paramref name="text"/> near the mouse when it is over the area.</summary>
        public static void Tip(Rect r, string text)
        {
            if (Event.current.type == EventType.Repaint && r.Contains(Event.current.mousePosition)) _tip = text;
        }

        /// <summary>Label followed by a "?" that announces the tooltip.</summary>
        public static void HelpLabel(Rect r, string text, string tip, int size = 21)
        {
            Label(r, text, size, Text);
            var mark = new Rect(r.x + Mathf.Min(TextWidth(text, size) + 8, r.width - 22), r.center.y - 10, 20, 20);
            Round(mark, Line);
            Label(mark, "?", 15, Muted, true, TextAnchor.MiddleCenter);
            Tip(r, tip);
        }

        /// <summary>To call last, to stay on top.</summary>
        public static void DrawTip()
        {
            if (_tip == null || Event.current.type != EventType.Repaint) return;
            const float textWidth = 420;
            float w = Mathf.Min(textWidth, TextWidth(_tip, 20) + 2), h = ParagraphHeight(_tip, w);
            var mouse = Event.current.mousePosition;
            var r = new Rect(Mathf.Min(mouse.x + 22, Width - w - 48), mouse.y + 26, w + 36, h + 28);
            if (r.yMax > Height - 10) r.y = mouse.y - r.height - 12;
            Round(r, Fade(Panel, 0.97f));
            Outline(r, Ice);
            Paragraph(new Rect(r.x + 18, r.y + 14, w, h), _tip, Text);
        }

        // ---- Lists ----

        private const float ScrollMargin = 16, ScrollWidth = 6, MinThumb = 36;
        private static readonly int ScrollHint = "TournoiDelom.Scroll".GetHashCode();
        /// <summary>Gap between the mouse and the top of the thumb while it is dragged.</summary>
        private static float _grab;

        /// <summary>
        /// Scrolling area, to close with GUI.EndScrollView. The scroll bar sits in the right margin of the panel, so that the lines keep the full
        /// width and stay aligned with the rest.
        /// </summary>
        public static void BeginList(Rect r, ref Vector2 scroll, float height)
        {
            ScrollBar(r, ref scroll.y, height);
            // The margin is part of the area: the wheel also works over the bar.
            scroll = GUI.BeginScrollView(new Rect(r.x, r.y, r.width + ScrollMargin, r.height), scroll, new Rect(0, 0, r.width, height), GUIStyle.none, GUIStyle.none);
        }

        /// <summary>Thin bar in the middle of the margin. That of IMGUI is gray, wide and stuck to the edge.</summary>
        private static void ScrollBar(Rect r, ref float scroll, float height)
        {
            var e = Event.current;
            int id = GUIUtility.GetControlID(ScrollHint, FocusType.Passive);
            bool held = GUIUtility.hotControl == id;
            float hidden = height - r.height;
            if (hidden <= 0)
            {
                if (held) GUIUtility.hotControl = 0;
                return;
            }
            scroll = Mathf.Clamp(scroll, 0, hidden);
            float size = Mathf.Min(r.height, Mathf.Max(MinThumb, r.height * r.height / height)), travel = r.height - size;
            var track = new Rect(r.xMax + (ScrollMargin - ScrollWidth) / 2, r.y, ScrollWidth, r.height);
            var thumb = new Rect(track.x, track.y + travel * scroll / hidden, ScrollWidth, size);
            bool over = new Rect(r.xMax, r.y, ScrollMargin, r.height).Contains(e.mousePosition);
            switch (e.type)
            {
                case EventType.Repaint:
                    Pill(track, Fade(Muted, 0.1f));
                    Pill(thumb, Fade(Muted, held ? 0.9f : over ? 0.7f : 0.45f));
                    return;
                case EventType.MouseUp when held:
                    GUIUtility.hotControl = 0;
                    e.Use();
                    return;
                case EventType.MouseDown when over && e.button == 0:
                    // Outside the thumb, it gets centered under the mouse.
                    _grab = e.mousePosition.y >= thumb.y && e.mousePosition.y <= thumb.yMax ? e.mousePosition.y - thumb.y : size / 2;
                    GUIUtility.hotControl = id;
                    break;
                case EventType.MouseDrag when held: break;
                default: return;
            }
            if (travel > 0) scroll = Mathf.Clamp01((e.mousePosition.y - _grab - track.y) / travel) * hidden;
            e.Use();
        }

        // ---- Controls ----

        public static bool Button(Rect r, string text, Color color, bool enabled = true, int size = 24)
        {
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            bool plain = color == Line; // secondary button: glass
            if (!enabled) Round(r, Fade(PanelLight, 0.6f));
            else if (plain) Round(r, hover ? Fade(Hover, 0.8f) : Fade(Line, 0.7f));
            else Round(r, hover ? Color.Lerp(color, Color.white, 0.18f) : color);
            Outline(r, new Color(1, 1, 1, enabled ? 0.2f : 0.07f));
            bool light = color.grayscale > 0.5f;
            Label(r, text, size, !enabled ? Muted : light ? Hex(0x10131F) : Text, true, TextAnchor.MiddleCenter);
            return enabled && Clicked(r);
        }

        /// <summary>Difficulty out of 10, from green to purple.</summary>
        public static Color OfDifficulty(int difficulty) =>
            difficulty <= 3 ? Good : difficulty <= 6 ? Gold : difficulty <= 8 ? Hex(0xFF8A4C) : Hex(0xD07BFF);

        public static float RatingWidth(MapRating rating, int size) => rating.IsKnown ? size + 6 + TextWidth(rating.Text, size, true) + 1 : 0;

        /// <summary>Star and difficulty of the map, on the left of the rectangle. Nothing if unknown.</summary>
        public static void Rating(Rect r, MapRating rating, int size = 20, float alpha = 1)
        {
            if (!rating.IsKnown || Event.current.type != EventType.Repaint) return;
            float width = RatingWidth(rating, size);
            var color = Fade(OfDifficulty(rating.Min), alpha);
            Icon(new Rect(r.x, r.center.y - size / 2f, size, size), Symbol.Star, color);
            Label(new Rect(r.x + size + 6, r.y, width - size - 6, r.height), rating.Text, size, color, true);
            Tip(new Rect(r.x, r.y, width, r.height), rating.IsExact ? Help.Rating : Help.RatingRange);
        }

        /// <summary>Color of a mappool category: the usual one for known mods, otherwise a stable one.</summary>
        public static Color OfCategory(string category)
        {
            switch ((category ?? "").Trim().ToUpperInvariant())
            {
                case "": return Line;
                case "NM": return Hex(0x5B8DEF);
                case "HD": return Hex(0xE0B040);
                case "HR": return Hex(0xE5484D);
                case "DT": return Hex(0xA45BEF);
                case "FM": return Hex(0x3FBF7F);
                case "TB": return Hex(0xF07A2B);
            }
            int hash = 7;
            foreach (char c in category.Trim().ToUpperInvariant()) hash = hash * 31 + c & 0xFFFF;
            return Color.HSVToRGB(hash % 360 / 360f, 0.6f, 0.85f);
        }

        public static bool Clicked(Rect r)
        {
            var e = Event.current;
            if (e.type != EventType.MouseDown || e.button != 0 || !r.Contains(e.mousePosition)) return false;
            GUI.FocusControl(null);
            e.Use();
            return true;
        }

        public static string Field(Rect r, string id, string value, int maxLength, string placeholder = "", bool password = false, Color? border = null)
        {
            bool focused = GUI.GetNameOfFocusedControl() == id;
            Round(r, Well);
            Outline(r, border is Color own ? focused ? Color.Lerp(own, Color.white, 0.5f) : own : focused ? Ice : Fade(Muted, 0.35f));
            GUI.SetNextControlName(id);
            value = password
                ? GUI.PasswordField(r, value ?? "", '•', maxLength, _fieldText)
                : GUI.TextField(r, value ?? "", maxLength, _fieldText);
            if (value.Length == 0 && !focused) Label(new Rect(r.x + 16, r.y, r.width - 32, r.height), placeholder, 22, Muted);
            return value;
        }

        /// <summary>Exclusive choice as adjoining buttons. Returns the chosen index.</summary>
        /// <param name="count">Number of options offered, if not all.</param>
        public static int Segments(Rect r, string[] options, int selected, bool enabled = true, int size = 20, string[] tips = null, int count = 0, Symbol[] icons = null)
        {
            Round(r, Well);
            if (count == 0) count = options.Length;
            float w = r.width / count;
            for (int i = 0; i < count; i++)
            {
                var cell = new Rect(r.x + i * w + 3, r.y + 3, w - 6, r.height - 6);
                bool active = i == selected;
                bool hover = enabled && !active && cell.Contains(Event.current.mousePosition);
                if (active) Round(cell, enabled ? Ice : Line);
                else if (hover) Round(cell, Hover);
                var color = active ? enabled ? Hex(0x10131F) : Text : Muted;
                if (icons == null) Label(cell, options[i], size, color, active, TextAnchor.MiddleCenter);
                else
                {
                    const float gap = 10;
                    float width = TextWidth(options[i], size, active) + 2, x = Mathf.Round(cell.center.x - (size + gap + width) / 2);
                    Icon(new Rect(x, cell.center.y - size / 2f, size, size), icons[i], color);
                    Label(new Rect(x + size + gap, cell.y, width, cell.height), options[i], size, color, active);
                }
                if (tips != null) Tip(cell, tips[i]);
                if (enabled && !active && Clicked(cell)) return i;
            }
            return selected;
        }

        /// <summary>Value between - and + buttons. Returns -1, 0 or 1.</summary>
        public static int Stepper(Rect r, string value, bool canDecrease, bool canIncrease)
        {
            int delta = 0;
            Round(r, Well);
            if (SignButton(new Rect(r.x + 3, r.y + 3, r.height - 6, r.height - 6), false, canDecrease)) delta = -1;
            Label(r, value, 22, Text, true, TextAnchor.MiddleCenter);
            if (SignButton(new Rect(r.xMax - r.height + 3, r.y + 3, r.height - 6, r.height - 6), true, canIncrease)) delta = 1;
            return delta;
        }

        /// <summary>"+" and "-" are drawn: in the font, they aren't in the middle of the line.</summary>
        private static bool SignButton(Rect r, bool plus, bool enabled)
        {
            bool clicked = Button(r, "", Line, enabled);
            var color = enabled ? Text : Muted;
            Fill(Centered(r, 14, 2), color);
            if (plus) Fill(Centered(r, 2, 14), color);
            return clicked;
        }

        /// <summary>Rectangle centered to the pixel: its size has the same parity as that of the container.</summary>
        private static Rect Centered(Rect r, float width, float height)
        {
            float Fit(float inner, float outer)
            {
                int o = Mathf.RoundToInt(outer * _scale), i = Mathf.Max(1, Mathf.RoundToInt(inner * _scale));
                return (i + ((o - i) & 1)) / _scale;
            }
            float w = Fit(width, r.width), h = Fit(height, r.height);
            return new Rect(r.center.x - w / 2, r.center.y - h / 2, w, h);
        }

        public static bool IconButton(Rect r, Symbol symbol, Color color, bool enabled = true, float size = 20)
        {
            bool clicked = Button(r, "", color, enabled);
            Icon(Centered(r, size, size), symbol, !enabled ? Muted : color.grayscale > 0.65f ? Hex(0x10131F) : Text);
            return clicked;
        }

        /// <summary>Checkbox. True if it was just clicked.</summary>
        public static bool Check(Rect r, string text, bool on)
        {
            bool clicked = Button(r, "", Line);
            const float size = 24, gap = 10;
            float width = TextWidth(text, 19, true) + 2, x = Mathf.Round(r.center.x - (size + gap + width) / 2);
            var box = new Rect(x, r.center.y - size / 2, size, size);
            Round(box, on ? Good : Well);
            Outline(box, on ? Good : Fade(Muted, 0.7f));
            if (on) Icon(new Rect(box.x + 3, box.y + 3, size - 6, size - 6), Symbol.Check, Hex(0x10131F));
            Label(new Rect(x + size + gap, r.y, width, r.height), text, 19, Text, true);
            return clicked;
        }

        /// <summary>Small outlined drawing, vertically centered in the line.</summary>
        public static void Badge(Rect line, Symbol symbol, Color color)
        {
            var r = new Rect(line.x, line.center.y - 12, BadgeWidth, 24);
            Round(r, Fade(color, 0.14f));
            Outline(r, Fade(color, 0.7f));
            Icon(Centered(r, 16, 16), symbol, color);
        }

        public const float BadgeWidth = 32;

        // ---- Shared labels ----

        public static readonly string[] WinConditions = { "Max combo", "Accuracy", "X-Accuracy" };
        public static readonly string[] Difficulties = { "Lenient", "Normal", "Strict" };
        public static readonly string[] Limits = { "Any hit", "Perfects only", "Pure only" };
        public static readonly string[] HoldRules = { "Normal", "Tap to end", "No holding" };

        public static Color Of(Judgement j)
        {
            switch (j)
            {
                case Judgement.XPerfect: return Hex(0x6FE9FF);
                case Judgement.PerfectMinus:
                case Judgement.PerfectPlus: return Hex(0x60FF4E);
                case Judgement.EarlyPerfect:
                case Judgement.LatePerfect: return Hex(0xD4FF4E);
                case Judgement.VeryEarly:
                case Judgement.VeryLate: return Hex(0xFF9A3D);
                case Judgement.TooEarly:
                case Judgement.TooLate: return Hex(0xFF4B4B);
                default: return Hex(0xD958FF);
            }
        }

        public static string NameOf(Judgement j)
        {
            switch (j)
            {
                case Judgement.XPerfect: return "X-Perfect";
                case Judgement.PerfectMinus: return "Perfect -";
                case Judgement.PerfectPlus: return "Perfect +";
                case Judgement.EarlyPerfect: return "EPerfect";
                case Judgement.LatePerfect: return "LPerfect";
                case Judgement.VeryEarly: return "Early";
                case Judgement.VeryLate: return "Late";
                case Judgement.TooEarly: return "Too early";
                case Judgement.TooLate: return "Too late";
                case Judgement.Miss: return "Miss";
                default: return "Overload";
            }
        }

        public static readonly string[] OffOn = { "Off", "On" };

        public static string Percent(float ratio) => (ratio * 100f).ToString("0.00", CultureInfo.InvariantCulture) + "%";
        public static string Time(double seconds) => (int)seconds / 60 + ":" + ((int)seconds % 60).ToString("00", CultureInfo.InvariantCulture);
        public static string Speed(float speed) => "x" + speed.ToString("0.00", CultureInfo.InvariantCulture);
        public static string Ms(float ms) => ms.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " ms";
    }
}
