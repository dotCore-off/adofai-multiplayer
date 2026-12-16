using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace TournoiDelom.UI
{
    /// <summary>Workshop thumbnails, downloaded on demand. The oldest are released beyond a limit.</summary>
    internal sealed class Thumbnails
    {
        private const int Capacity = 80;

        private readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>();
        private readonly Queue<string> _order = new Queue<string>();

        /// <summary>The thumbnail, or null until it is loaded (or if it is unreadable).</summary>
        public Texture2D Get(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            if (_textures.TryGetValue(url, out var texture)) return texture;

            _textures[url] = null; // request in progress
            _order.Enqueue(url);
            if (_order.Count > Capacity)
            {
                string oldest = _order.Dequeue();
                if (_textures[oldest] != null) Object.Destroy(_textures[oldest]);
                _textures.Remove(oldest);
            }

            // Steam's image server does the resizing.
            string small = url.Contains("?") ? url : url + "?imw=192&imh=108&ima=fit";
            var request = UnityWebRequestTexture.GetTexture(small, nonReadable: true);
            request.SendWebRequest().completed += _ =>
            {
                if (request.result == UnityWebRequest.Result.Success)
                {
                    var loaded = DownloadHandlerTexture.GetContent(request);
                    if (_textures.ContainsKey(url)) _textures[url] = loaded;
                    else Object.Destroy(loaded);
                }
                request.Dispose();
            };
            return null;
        }
    }
}
