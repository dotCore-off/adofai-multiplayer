using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ADOFAI.SteamIntegration;
using Steamworks;
using Steamworks.Ugc;

namespace TournoiDelom.Game
{
    public enum WorkshopSort { Trending, MostSubscribed, Newest }

    /// <summary>Une map trouvée sur le Workshop.</summary>
    public sealed class WorkshopMap
    {
        public ulong Id;
        public string Title;
        public string PreviewUrl;
        public ulong Subscribers;
        /// <summary>D'après les étiquettes : une fourchette.</summary>
        public MapRating Rating;
        internal Friend Owner;
        private string _author;

        /// <summary>Steam charge les noms en arrière-plan : vide tant qu'il ne connaît pas celui-ci.</summary>
        public string Author
        {
            get
            {
                if (_author != null) return _author;
                string name = Owner.Name;
                if (string.IsNullOrEmpty(name) || name == "[unknown]") return "";
                return _author = name;
            }
        }
    }

    /// <summary>
    /// Accès au Workshop. Isolé ici : c'est la seule classe qui dépend de la bibliothèque Steam.
    /// </summary>
    internal static class SteamMaps
    {
        private const int TrendDays = 30;

        public static bool Available => SteamController.initialized;

        public static List<(string Dir, ulong Id)> InstalledDirectories()
        {
            var result = new List<(string, ulong)>();
            if (!Available) return result;
            foreach (var item in SteamWorkshop.items)
                if (IsUpToDate(item) && !string.IsNullOrEmpty(item.Directory)) result.Add((item.Directory, item.Id.Value));
            return result;
        }

        /// <summary>Dossier de la map si elle est installée et à jour, sinon null.</summary>
        public static string FindDirectory(ulong id)
        {
            if (!Available) return null;
            var item = new Item(id);
            return IsUpToDate(item) && !string.IsNullOrEmpty(item.Directory) ? item.Directory : null;
        }

        private static bool IsUpToDate(Item item) =>
            item.IsInstalled && !item.NeedsUpdate && !item.IsDownloading && !item.IsDownloadPending;

        /// <summary>Abonne le joueur à la map et demande son téléchargement en priorité.</summary>
        public static async void Download(ulong id)
        {
            try
            {
                var item = new Item(id);
                if (!item.IsSubscribed && !await item.Subscribe()) Main.Log("Workshop subscription refused for " + id);
                if (!new Item(id).Download(highPriority: true)) Main.Log("Workshop download refused for " + id);
            }
            catch (Exception e) { Main.LogError(e); }
        }

        public static bool IsDownloading(ulong id)
        {
            var item = new Item(id);
            return item.IsDownloading || item.IsDownloadPending;
        }

        public static float Progress(ulong id)
        {
            var item = new Item(id);
            return item.IsDownloading ? item.DownloadAmount : 0f;
        }

        /// <summary>Une page de résultats (numérotée à partir de 1) et le nombre total de maps trouvées.</summary>
        /// <param name="level">Tranche de difficulté, 0 pour toutes.</param>
        public static async Task<(List<WorkshopMap> Maps, int Total)> Search(string text, WorkshopSort sort, int level, int page)
        {
            var query = Query.Items;
            if (text.Length > 0) query = query.WhereSearchText(text).RankedByTextSearch();
            else if (sort == WorkshopSort.Trending) query = query.RankedByTrend().WithTrendDays(TrendDays);
            else if (sort == WorkshopSort.MostSubscribed) query = query.RankedByTotalUniqueSubscriptions();
            else query = query.RankedByPublicationDate();
            // Étiquettes ajoutées par l'éditeur du jeu. « Normal » est l'ancien nom de « Medium ».
            if (level == 1) query = query.WithTag("Easy");
            else if (level == 2) query = query.WithTag("Medium").WithTag("Normal").MatchAnyTag();
            else if (level == 3) query = query.WithTag("Tough");
            else if (level == 4) query = query.WithTag("Very Tough");
            // Une map qui demande un DLC absent serait injouable pour l'host.
            foreach (var dlc in DLCManager.DLCManagers)
                if (!string.IsNullOrEmpty(dlc.steamWorkshopTag) && !dlc.installed) query = query.WithoutTag(dlc.steamWorkshopTag);
            return await Run(query, page);
        }

        public static Task<(List<WorkshopMap> Maps, int Total)> Find(ulong id) => Run(Query.Items.WithFileId(id), 1);

        private static async Task<(List<WorkshopMap>, int)> Run(Query query, int page)
        {
            var result = await query.GetPageAsync(page);
            if (result == null) throw new InvalidOperationException("Steam did not answer.");
            using (var r = result.Value)
            {
                var maps = r.Entries.Where(i => i.Result == Result.OK && !string.IsNullOrEmpty(i.Title)).Select(i => new WorkshopMap
                {
                    Id = i.Id.Value,
                    Title = MapLibrary.StripTags(i.Title),
                    PreviewUrl = i.PreviewImageUrl,
                    Subscribers = i.NumSubscriptions,
                    Rating = MapRating.FromTags(i.Tags),
                    Owner = i.Owner
                }).ToList();
                foreach (var m in maps) SteamFriends.RequestUserInformation(m.Owner.Id, nameonly: true);
                return (maps, r.TotalCount);
            }
        }
    }
}
