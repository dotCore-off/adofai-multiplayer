using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TournoiDelom.UI
{
    /// <summary>
    /// Crossfade: a photo of the screen is taken right before the change, then fades out over the new scene. On a green background, it only touches
    /// what is opaque in the new scene: any hue between the green and an element would partly escape the chroma key.
    /// </summary>
    internal sealed class SceneFade
    {
        private const float Seconds = 0.45f;
        /// <summary>A long frame (level loading) must not swallow the fade.</summary>
        private const float MaxStep = 1 / 20f;
        /// <summary>Leaves out the rounded corners of the panels, where the background shows.</summary>
        private const float Corner = 3;

        private RenderTexture _photo;
        private Action _change;
        private float _left;
        private int _drawnFrame = -10, _steppedFrame;
        private bool _failed;
        /// <summary>Opaque areas of the last drawn scene and of the photo, when the background is green.</summary>
        private readonly List<Rect> _areas = new List<Rect>(), _photoAreas = new List<Rect>();
        private bool _onGreen, _photoOnGreen;

        /// <summary>Applies <paramref name="change"/> at the end of the current frame, or at once if nothing is on screen.</summary>
        public void Start(Action change)
        {
            bool visible = Time.frameCount - _drawnFrame <= 1;
            if (visible && !_failed) _change = change;
            else
            {
                _change = null;
                _left = 0;
                change();
            }
        }

        /// <summary>The frame is fully drawn: time for the photo.</summary>
        public void EndOfFrame()
        {
            if (_change == null) return;
            var change = _change;
            _change = null;
            _left = _drawnFrame == Time.frameCount && Take() ? 1 : 0;
            _photoOnGreen = _onGreen;
            _photoAreas.Clear();
            _photoAreas.AddRange(_areas);
            change();
        }

        /// <summary>To call once the scene is drawn.</summary>
        /// <param name="opaque">Opaque areas of the scene on a green background, null without one.</param>
        public void Draw(List<Rect> opaque)
        {
            if (Event.current.type != EventType.Repaint) return;
            _drawnFrame = Time.frameCount;
            _onGreen = opaque != null;
            _areas.Clear();
            if (_onGreen) _areas.AddRange(opaque);
            if (_onGreen != _photoOnGreen) _left = 0; // the background just changed
            if (_left <= 0) return;
            float alpha = Mathf.SmoothStep(0, 1, _left);
            if (!_onGreen) DrawPhoto(new Rect(0, 0, Theme.Width, Theme.Height), alpha);
            foreach (var area in _areas)
            {
                // Where the old scene was green, the new element comes out of a dark panel instead.
                Theme.Round(area, Theme.Fade(Theme.Panel, alpha));
                foreach (var old in _photoAreas)
                {
                    var common = Rect.MinMaxRect(Mathf.Max(area.x, old.x) + Corner, Mathf.Max(area.y, old.y) + Corner,
                        Mathf.Min(area.xMax, old.xMax) - Corner, Mathf.Min(area.yMax, old.yMax) - Corner);
                    if (common.width > 0 && common.height > 0) DrawPhoto(common, alpha);
                }
            }
            if (_steppedFrame == Time.frameCount) return;
            _steppedFrame = Time.frameCount;
            _left -= Mathf.Min(Time.unscaledDeltaTime, MaxStep) / Seconds;
            if (_left <= 0) Release();
        }

        /// <summary>The part of the photo that was at this place.</summary>
        private void DrawPhoto(Rect r, float alpha)
        {
            var color = GUI.color;
            GUI.color = new Color(1, 1, 1, alpha);
            GUI.DrawTextureWithTexCoords(r, _photo, new Rect(r.x / Theme.Width, 1 - r.yMax / Theme.Height, r.width / Theme.Width, r.height / Theme.Height), true);
            GUI.color = color;
        }

        private bool Take()
        {
            var active = RenderTexture.active;
            var screen = RenderTexture.GetTemporary(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
            try
            {
                ScreenCapture.CaptureScreenshotIntoRenderTexture(screen);
                if (_photo == null || _photo.width != Screen.width || _photo.height != Screen.height)
                {
                    Release();
                    // No alpha channel: that of the screen means nothing, and would make the photo transparent.
                    var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float) ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.RGB565;
                    _photo = new RenderTexture(Screen.width, Screen.height, 0, format) { name = "TournoiDelom Fade", hideFlags = HideFlags.HideAndDontSave };
                }
                // Direct3D stores rows from top to bottom: the photo comes upside down.
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11 || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D12) Graphics.Blit(screen, _photo, new Vector2(1, -1), new Vector2(0, 1));
                else Graphics.Blit(screen, _photo);
                return true;
            }
            catch (Exception e)
            {
                _failed = true; // scenes then change without a fade
                Main.LogError(e);
                return false;
            }
            finally
            {
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(screen);
            }
        }

        private void Release()
        {
            if (_photo == null) return;
            _photo.Release();
            UnityEngine.Object.Destroy(_photo);
            _photo = null;
        }

        public void Dispose()
        {
            _change = null;
            _left = 0;
            Release();
        }
    }
}
