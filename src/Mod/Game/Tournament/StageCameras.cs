using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace TournoiDelom.Game.Tournament
{
    /// <summary>
    /// Renders the cameras of the level several times per frame, each time into the texture of a screen, and prevents the normal full-screen render,
    /// which the interface would cover.
    /// </summary>
    internal sealed class StageCameras
    {
        private static readonly AccessTools.FieldRef<scrCamera, RenderTexture> GameTexture =
            AccessTools.FieldRefAccess<scrCamera, RenderTexture>("camRT");

        private readonly Dictionary<object, RenderTexture> _textures = new Dictionary<object, RenderTexture>();
        private readonly List<(Camera Camera, RenderTexture Target)> _cameras = new List<(Camera, RenderTexture)>();
        private readonly FilterClocks _filters = new FilterClocks();
        private readonly List<Camera> _disabled = new List<Camera>();
        private RenderTexture _intermediate;
        private Material _quad;
        private Texture _quadTexture;
        private int _shots;

        public RenderTexture TextureOf(object key) => _textures.TryGetValue(key, out var texture) ? texture : null;

        public void Begin()
        {
            _cameras.Clear();
            _filters.Clear();
            _shots = 0;
            var game = scrCamera.instance;
            var gameTexture = GameTexture(game);
            // The game shows the picture of the previous frame, which here would be that of another screen: the quad comes last.
            foreach (var camera in Camera.allCameras.OrderBy(c => c.targetTexture == null).ThenBy(c => c.depth))
            {
                var target = camera.targetTexture;
                if (target != null && target != gameTexture) continue; // intermediate render of the level itself
                _cameras.Add((camera, target));
                _filters.Add(camera);
            }
            _quad = game.quad != null && game.quad.activeInHierarchy ? game.quad.GetComponent<MeshRenderer>().material : null;
            _quadTexture = _quad != null ? _quad.mainTexture : null;
        }

        /// <param name="key">Screen to fill.</param>
        public void Shoot(object key, int height)
        {
            height = Mathf.Clamp(height, 16, Screen.height);
            int width = Mathf.Max(16, Mathf.RoundToInt((float)height * Screen.width / Screen.height));
            _textures.TryGetValue(key, out var final);
            Fit(ref final, width, height);
            _textures[key] = final;
            Fit(ref _intermediate, width, height);

            if (_shots++ > 0) _filters.Rewind();
            // The game renders three cameras into a texture, which a fourth one shows on a full-screen quad.
            if (_quad != null) _quad.mainTexture = _intermediate;
            foreach (var (camera, target) in _cameras)
            {
                camera.targetTexture = target == null ? final : _intermediate;
                camera.Render();
            }
        }

        private static void Fit(ref RenderTexture texture, int width, int height)
        {
            if (texture != null && texture.width == width && texture.height == height) return;
            Release(texture);
            texture = new RenderTexture(width, height, 24) { name = "TournoiDelom Screen", hideFlags = HideFlags.HideAndDontSave };
        }

        public void End()
        {
            if (_quad != null) _quad.mainTexture = _quadTexture;
            foreach (var (camera, target) in _cameras)
            {
                camera.targetTexture = target;
                camera.enabled = false;
                _disabled.Add(camera);
            }
        }

        /// <summary>Turns the game cameras back on after the skipped full-screen render.</summary>
        public void Restore()
        {
            foreach (var camera in _disabled)
                if (camera != null) camera.enabled = true;
            _disabled.Clear();
        }

        public void ReleaseTextures()
        {
            foreach (var texture in _textures.Values) Release(texture);
            _textures.Clear();
            Release(_intermediate);
            _intermediate = null;
        }

        private static void Release(RenderTexture texture)
        {
            if (texture == null) return;
            texture.Release();
            UnityEngine.Object.Destroy(texture);
        }
    }
}
