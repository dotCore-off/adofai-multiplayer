using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace TournoiDelom.UI
{
    /// <summary>
    /// Fondu enchaîné : une photo de l'écran est prise juste avant le changement, puis s'efface par-dessus la nouvelle scène.
    /// Pas sur fond vert : les teintes intermédiaires entre le vert et les panneaux échapperaient en partie à l'incrustation.
    /// </summary>
    internal sealed class SceneFade
    {
        private const float Seconds = 0.45f;
        /// <summary>Une image longue (niveau qui se charge) ne doit pas avaler le fondu.</summary>
        private const float MaxStep = 1 / 20f;

        private RenderTexture _photo;
        private Action _change;
        private float _left;
        private int _drawnFrame = -10, _steppedFrame;
        private bool _failed;

        /// <summary>Applique <paramref name="change"/> à la fin de l'image en cours, ou tout de suite si rien n'est à l'écran.</summary>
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

        /// <summary>L'image est entièrement dessinée : c'est le moment de la photo.</summary>
        /// <param name="cut">La nouvelle scène remplace l'ancienne d'un coup, sans fondu.</param>
        public void EndOfFrame(bool cut)
        {
            if (_change == null) return;
            var change = _change;
            _change = null;
            _left = !cut && _drawnFrame == Time.frameCount && Take() ? 1 : 0;
            if (cut) Release(); // un fondu commencé juste avant s'arrête là
            change();
        }

        /// <summary>À appeler une fois la scène dessinée.</summary>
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
                    // Sans canal alpha : celui de l'écran n'a pas de sens, et rendrait la photo transparente.
                    var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float) ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.RGB565;
                    _photo = new RenderTexture(Screen.width, Screen.height, 0, format) { name = "TournoiDelom Fade", hideFlags = HideFlags.HideAndDontSave };
                }
                // Direct3D range les lignes de haut en bas : la photo arrive à l'envers.
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11 || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D12) Graphics.Blit(screen, _photo, new Vector2(1, -1), new Vector2(0, 1));
                else Graphics.Blit(screen, _photo);
                return true;
            }
            catch (Exception e)
            {
                _failed = true; // les scènes changent alors sans fondu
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
