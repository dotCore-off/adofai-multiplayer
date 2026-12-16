using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>Images fournies avec le mod : emotes et emojis du chat.</summary>
    internal static class Sprites
    {
        // Par réflexion : une surcharge voisine utilise ReadOnlySpan, inconnu du compilateur pour .NET Framework.
        private static readonly Func<Texture2D, byte[], bool> LoadImage = AccessTools.MethodDelegate<Func<Texture2D, byte[], bool>>(
            AccessTools.Method(typeof(ImageConversion), nameof(LoadImage), new[] { typeof(Texture2D), typeof(byte[]) }));

        private static readonly Dictionary<string, Texture2D> Textures = new Dictionary<string, Texture2D>();

        public static Texture2D Get(string name)
        {
            if (Textures.TryGetValue(name, out var texture) && texture != null) return texture;
            texture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            using (var stream = typeof(Sprites).Assembly.GetManifestResourceStream("Emotes." + name))
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                LoadImage(texture, memory.ToArray());
            }
            return Textures[name] = texture;
        }

        public static void Dispose()
        {
            foreach (var texture in Textures.Values) UnityEngine.Object.Destroy(texture);
            Textures.Clear();
        }
    }
}
