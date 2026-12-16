using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TournoiDelom.Game;
using TournoiDelom.Game.Tournament;
using TournoiDelom.Protocol;
using UnityEngine;
using UnityEngine.Networking;

namespace TournoiDelom.UI
{
    /// <summary>
    /// Image et difficulté des maps du mappool, lues dans la map installée, ou à défaut dans l'aperçu du Workshop.
    /// Les images sont réduites : un pool entier en pleine résolution prendrait des centaines de Mo.
    /// </summary>
    internal sealed class PoolImages
    {
        private const int Width = 640;

        public sealed class Item
        {
            public RenderTexture Image;
            public MapRating Rating;
            internal bool Installed;
        }

        private readonly Dictionary<string, Item> _items = new Dictionary<string, Item>();
        private readonly Queue<(Item, PoolMap)> _waiting = new Queue<(Item, PoolMap)>();
        private bool _busy;

        public Item Get(PoolMap map)
        {
            string key = map.Uid;
            if (_items.TryGetValue(key, out var item))
            {
                if (item.Image == null || item.Image.IsCreated()) return item;
                item.Image.Release(); // contenu perdu avec le périphérique graphique (changement de mode d'affichage)
                UnityEngine.Object.Destroy(item.Image);
                item.Image = null;
                item.Installed = false;
            }
            else _items[key] = item = new Item { Rating = map.Map.Kind == MapKind.Official ? MapLibrary.OfficialRating(map.Map.Id) : map.Rating };
            _waiting.Enqueue((item, map));
            LoadNext();
            return item;
        }

        /// <summary>Les maps installées depuis la dernière lecture ont maintenant leur image et leur difficulté.</summary>
        public void Refresh(IEnumerable<PoolMap> maps)
        {
            foreach (var map in maps)
            {
                var item = Get(map);
                if (!item.Installed && !_waiting.Contains((item, map))) _waiting.Enqueue((item, map));
            }
            LoadNext();
        }

        public void Dispose()
        {
            _waiting.Clear();
            foreach (var item in _items.Values) SetImage(item, null);
            _items.Clear();
        }

        /// <summary>Une map à la fois, pour ne pas figer l'affichage à l'ouverture du pool.</summary>
        private async void LoadNext()
        {
            if (_busy) return;
            _busy = true;
            while (_waiting.Count > 0)
            {
                var (item, map) = _waiting.Dequeue();
                try { await Load(item, map); }
                catch (Exception e) { Main.LogError(e); }
            }
            _busy = false;
        }

        private static async Task Load(Item item, PoolMap map)
        {
            string url = null, dir = MapLibrary.DirectoryOf(map.Map);
            if (dir != null && !item.Installed)
            {
                var info = await Task.Run(() =>
                {
                    string file = MapLibrary.FindLevelFile(dir);
                    return file == null ? null : MapDetails.Read(file);
                });
                if (info != null && info.Rating.IsKnown) item.Rating = info.Rating;
                item.Installed = true;
                if (info?.ImagePath != null) url = new Uri(info.ImagePath).AbsoluteUri;
            }
            if (url == null && item.Image == null && !string.IsNullOrEmpty(map.PreviewUrl))
                url = map.PreviewUrl.Contains("?") ? map.PreviewUrl : map.PreviewUrl + "?imw=" + Width + "&imh=360&ima=fit";
            if (url == null) return;

            var done = new TaskCompletionSource<bool>();
            using (var request = UnityWebRequestTexture.GetTexture(url, nonReadable: true))
            {
                request.timeout = 20;
                request.SendWebRequest().completed += _ => done.TrySetResult(true);
                await done.Task;
                if (request.result != UnityWebRequest.Result.Success) return;
                var loaded = DownloadHandlerTexture.GetContent(request);
                SetImage(item, Shrink(loaded));
                UnityEngine.Object.Destroy(loaded);
            }
        }

        private static RenderTexture Shrink(Texture2D source)
        {
            int width = Mathf.Min(Width, source.width);
            var result = new RenderTexture(width, Mathf.Max(1, width * source.height / source.width), 0) { name = "TournoiDelom Mappool", hideFlags = HideFlags.HideAndDontSave };
            var active = RenderTexture.active;
            Graphics.Blit(source, result);
            RenderTexture.active = active;
            return result;
        }

        private static void SetImage(Item item, RenderTexture image)
        {
            if (item.Image != null)
            {
                item.Image.Release();
                UnityEngine.Object.Destroy(item.Image);
            }
            item.Image = image;
        }
    }
}
