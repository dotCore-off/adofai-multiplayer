using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace TournoiDelom.UI
{
    /// <summary>
    /// Crossfade: a photo of the screen is taken right before the change, then fades out over the new scene. Not on a green background: the hues
    /// between the green and the panels would partly escape the chroma key.
    /// </summary>
    internal sealed class SceneFade
    {
        private const float Seconds = 0.45f;
        /// <summary>A long frame (level loading) must not swallow the fade.</summary>
        private const float MaxStep = 1 / 20f;

        private RenderTexture _photo;
        private Action _change;
        private float _left;
        private int _drawnFrame = -10, _steppedFrame;
        private bool _failed;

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
        /// <param name="cut">The new scene replaces the old one at once, without a fade.</param>
        public void EndOfFrame(bool cut)
        {
            if (_change == null) return;
            var change = _change;
            _change = null;
            _left = !cut && _drawnFrame == Time.frameCount && Take() ? 1 : 0;
            if (cut) Release(); // stops a fade that was still running
            change();
        }

        /// <summary>To call once the scene is drawn.</summary>
        public void Draw()
        {
            if (Event.current.type != EventType.Repaint) return;
            _drawnFrame = Time.frameCount;
            if (_left <= 0) return;
            var color = GUI.color;
            GUI.color = new Color(1, 1, 1, Mathf.SmoothStep(0, 1, _left));
            GUI.DrawTexture(new Rect(0, 0, Theme.Width, Theme.Height), _photo, ScaleMode.StretchToFill, true);
            GUI.color = color;
            if (_steppedFrame == Time.frameCount) return;
            _steppedFrame = Time.frameCount;
            _left -= Mathf.Min(Time.unscaledDeltaTime, MaxStep) / Seconds;
            if (_left <= 0) Release();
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
