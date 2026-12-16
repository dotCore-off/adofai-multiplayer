using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace TournoiDelom.Game.Tournament
{
    /// <summary>
    /// Rend plusieurs fois par frame la pile de caméras du niveau, chaque fois dans la texture d'un écran,
    /// et empêche le rendu normal en plein écran, qui serait recouvert par l'interface.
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
            // Le jeu affiche l'image de la frame précédente ; ici, ce serait celle d'un autre écran : le panneau passe en dernier.
            foreach (var camera in Camera.allCameras.OrderBy(c => c.targetTexture == null).ThenBy(c => c.depth))
            {
                var target = camera.targetTexture;
                if (target != null && target != gameTexture) continue; // rendu intermédiaire propre au niveau
                _cameras.Add((camera, target));
                _filters.Add(camera);
            }
            _quad = game.quad != null && game.quad.activeInHierarchy ? game.quad.GetComponent<MeshRenderer>().material : null;
            _quadTexture = _quad != null ? _quad.mainTexture : null;
        }

        /// <param name="key">Écran à remplir.</param>
        public void Shoot(object key, int height)
        {
            height = Mathf.Clamp(height, 16, Screen.height);
            int width = Mathf.Max(16, Mathf.RoundToInt((float)height * Screen.width / Screen.height));
            _textures.TryGetValue(key, out var final);
            Fit(ref final, width, height);
            _textures[key] = final;
            Fit(ref _intermediate, width, height);

            if (_shots++ > 0) _filters.Rewind();
            // Le jeu rend ses trois caméras dans une texture, qu'une quatrième affiche sur un panneau plein écran.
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

        /// <summary>Réactive les caméras du jeu, coupées le temps d'éviter le rendu plein écran.</summary>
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
