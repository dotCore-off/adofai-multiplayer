using System;
using System.Collections.Generic;
using System.Linq;
using TournoiDelom.Game.Tournament;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>Full-screen background: the game or the picture of the map, heavily blurred, under two slowly drifting glows.</summary>
    internal sealed class Backdrop
    {
        private const int Height = 180;
        private const int Levels = 3;
        private const float SceneInterval = 1 / 30f;

        private readonly List<Camera> _cameras = new List<Camera>();
        private RenderTexture _scene, _picture;
        private Texture _wantedPicture, _blurredPicture;
        /// <summary>Copy of <see cref="_picture"/> without green, for the panels of stream mode, and the picture it comes from.</summary>
        private Texture2D _panels;
        private Texture _panelsPicture;
        private bool _wantsPanels;
        private int _sceneWantedAt = -10;
        private float _nextScene;
        private bool _failed;

        public Backdrop() { Application.onBeforeRender += Render; }

        public void Dispose()
        {
            Application.onBeforeRender -= Render;
            Release(ref _scene);
            Release(ref _picture);
            if (_panels != null) UnityEngine.Object.Destroy(_panels);
        }

        /// <summary>The game, blurred live, behind the menus.</summary>
        public void DrawScene()
        {
            if (Event.current.type != EventType.Repaint) return;
            // Outdated picture: the menu just opened, and the right one comes with the next frame.
            bool fresh = Time.frameCount - _sceneWantedAt < 5;
            _sceneWantedAt = Time.frameCount;
            Draw(fresh ? _scene : null, Theme.Fire, Theme.Ice, 0.6f);
        }

        /// <summary>A still picture, blurred only once.</summary>
        public void DrawPicture(Texture picture, Color left, Color right)
        {
            if (Event.current.type != EventType.Repaint) return;
            _wantedPicture = picture;
            Draw(picture != null && picture == _blurredPicture ? _picture : null, left, right, 0.62f);
        }

        /// <summary>The same blurred picture, for panels laid on the green background. Null until it is ready.</summary>
        public Texture ForPanels(Texture picture)
        {
            if (Event.current.type != EventType.Repaint) return null;
            _wantedPicture = picture;
            _wantsPanels = true;
            return picture != null && picture == _panelsPicture ? _panels : null;
        }

        private static void Draw(Texture image, Color left, Color right, float dim)
        {
            var full = new Rect(0, 0, Theme.Width, Theme.Height);
            Theme.Fill(full, new Color(0.035f, 0.045f, 0.1f));
            if (image != null)
            {
                GUI.DrawTexture(full, image, ScaleMode.ScaleAndCrop, false);
                Theme.Fill(full, new Color(0.02f, 0.025f, 0.07f, dim));
            }
            float t = Time.realtimeSinceStartup;
            var drift = new Vector2(Mathf.Sin(t * 0.21f), Mathf.Cos(t * 0.17f)) * 70;
            float pulse = 0.3f + 0.05f * Mathf.Sin(t * 0.6f);
            Theme.Glow(new Vector2(Theme.Width * 0.06f, 120) + drift, 900, Theme.Fade(left, pulse));
            Theme.Glow(new Vector2(Theme.Width * 0.94f, 120) - drift, 900, Theme.Fade(right, pulse));
            Theme.Glow(new Vector2(Theme.Width * 0.3f, Theme.Height) - drift, 700, Theme.Fade(left, 0.13f));
            Theme.Glow(new Vector2(Theme.Width * 0.7f, Theme.Height) + drift, 700, Theme.Fade(right, 0.13f));
        }

        // ---- Blur ----

        private void Render()
        {
            if (_failed) return;
            var active = RenderTexture.active;
            try
            {
                if (_wantedPicture != _blurredPicture || (_picture != null && !_picture.IsCreated()))
                {
                    _blurredPicture = _wantedPicture;
                    if (_wantedPicture != null) Blur(_wantedPicture, ref _picture);
                }
                if (_wantsPanels && _blurredPicture != null && _panelsPicture != _blurredPicture) RemoveGreen();
                _wantsPanels = false;
                if (Time.frameCount - _sceneWantedAt > 1 || Time.realtimeSinceStartup < _nextScene) return;
                _nextScene = Time.realtimeSinceStartup + SceneInterval;
                RenderScene();
            }
            catch (Exception e)
            {
                _failed = true; // the glows remain
                Main.LogError(e);
            }
            finally { RenderTexture.active = active; }
        }

        /// <summary>
        /// Renders the cameras that draw on screen a second time, in small. In a level, that's only the quad showing the picture already rendered by
        /// the game.
        /// </summary>
        private void RenderScene()
        {
            _cameras.Clear();
            _cameras.AddRange(Camera.allCameras.Where(c => c.targetTexture == null).OrderBy(c => c.depth));
            if (_cameras.Count == 0) return;
            var shot = RenderTexture.GetTemporary(WidthFor((float)Screen.width / Screen.height), Height, 24);
            try
            {
                foreach (var camera in _cameras)
                    using (new FilterClocks(camera))
                    {
                        camera.targetTexture = shot;
                        try { camera.Render(); }
                        finally { camera.targetTexture = null; }
                    }
                Blur(shot, ref _scene);
            }
            finally { RenderTexture.ReleaseTemporary(shot); }
        }

        /// <summary>
        /// A chroma key compares hues, even dark ones: a greenish, yellow or cyan picture would make holes in the panels. Green is capped at the
        /// average of red and blue, which keeps every hue as far from pure green as gray. The picture is small, and read back once per map.
        /// </summary>
        private void RemoveGreen()
        {
            if (_panels == null || _panels.width != _picture.width)
            {
                if (_panels != null) UnityEngine.Object.Destroy(_panels);
                _panels = new Texture2D(_picture.width, _picture.height, TextureFormat.RGBA32, false)
                    { name = "TournoiDelom Panels", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            }
            RenderTexture.active = _picture;
            _panels.ReadPixels(new Rect(0, 0, _picture.width, _picture.height), 0, 0, false);
            var pixels = _panels.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                // Opaque: a transparent picture would let the green background through.
                pixels[i] = new Color32(p.r, (byte)Math.Min(p.g, (p.r + p.b) / 2), p.b, 255);
            }
            _panels.SetPixels32(pixels);
            _panels.Apply(false);
            _panelsPicture = _blurredPicture;
        }

        private static int WidthFor(float aspect) => Mathf.Clamp(Mathf.RoundToInt(Height * aspect), 16, Height * 4);

        /// <summary>Successive reductions then enlargements: a wide blur without shipping a shader.</summary>
        private static void Blur(Texture source, ref RenderTexture result)
        {
            int width = WidthFor((float)source.width / source.height);
            if (result == null || result.width != width)
            {
                Release(ref result);
                result = new RenderTexture(width, Height, 0) { name = "TournoiDelom Backdrop", hideFlags = HideFlags.HideAndDontSave };
            }
            Graphics.Blit(source, result);
            var current = RenderTexture.GetTemporary(width, Height, 0);
            Graphics.Blit(result, current);
            for (int level = 1; level <= Levels; level++) Step(ref current, width >> level, Height >> level);
            for (int level = Levels; level >= 0; level--)
            {
                Step(ref current, width >> level, Height >> level);
                Soften(current);
            }
            Graphics.Blit(current, result);
            RenderTexture.ReleaseTemporary(current);
        }

        private static void Step(ref RenderTexture current, int width, int height)
        {
            var next = RenderTexture.GetTemporary(width, height, 0);
            next.filterMode = FilterMode.Bilinear;
            Graphics.Blit(current, next);
            RenderTexture.ReleaseTemporary(current);
            current = next;
        }

        /// <summary>Two opposite shifts of half a pixel: each averages four neighbors.</summary>
        private static void Soften(RenderTexture texture)
        {
            var other = RenderTexture.GetTemporary(texture.width, texture.height, 0);
            other.filterMode = FilterMode.Bilinear;
            var half = new Vector2(0.5f / texture.width, 0.5f / texture.height);
            Graphics.Blit(texture, other, Vector2.one, half);
            Graphics.Blit(other, texture, Vector2.one, -half);
            RenderTexture.ReleaseTemporary(other);
        }

        private static void Release(ref RenderTexture texture)
        {
            if (texture == null) return;
            texture.Release();
            UnityEngine.Object.Destroy(texture);
            texture = null;
        }
    }
}
