using System;
using System.Collections.Generic;
using System.Linq;

namespace TournoiDelom.Game
{
    /// <summary>Standard garde l'ordre reçu : celui du jeu, ou celui du Workshop.</summary>
    public enum MapOrder { Standard, Title, Artist, Easiest, Hardest, Newest }

    /// <summary>Ordre et filtre de difficulté des listes de maps.</summary>
    public static class MapSorting
    {
        /// <summary>Tranches de difficulté : celles des étiquettes du Workshop. La première ne filtre rien.</summary>
        public static readonly string[] Levels = { "Any", "1–3", "4–6", "7–9", "10" };

        /// <summary>Une map sans note connue n'apparaît que sans filtre.</summary>
        public static bool Matches(MapRating rating, int level) =>
            level == 0 || (rating.IsKnown && (rating.Min <= 3 ? 1 : rating.Min <= 6 ? 2 : rating.Min <= 9 ? 3 : 4) == level);

        /// <summary>À égalité, l'ordre alphabétique. Les maps sans note sont toujours à la fin.</summary>
        public static List<T> Sort<T>(IEnumerable<T> maps, MapOrder order, Func<T, string> title, Func<T, MapRating> rating, Func<T, string> artist = null, Func<T, DateTime> added = null)
        {
            var text = StringComparer.CurrentCultureIgnoreCase;
            switch (order)
            {
                case MapOrder.Title: return maps.OrderBy(title, text).ToList();
                case MapOrder.Artist when artist != null:
                    return maps.OrderBy(m => string.IsNullOrEmpty(artist(m))).ThenBy(artist, text).ThenBy(title, text).ToList();
                case MapOrder.Easiest: return ByRating(1);
                case MapOrder.Hardest: return ByRating(-1);
                case MapOrder.Newest when added != null: return maps.OrderByDescending(added).ThenBy(title, text).ToList();
                default: return maps.ToList();
            }
            List<T> ByRating(int sign) => maps.OrderBy(m => !rating(m).IsKnown).ThenBy(m => sign * (rating(m).Min + rating(m).Max)).ThenBy(title, text).ToList();
        }
    }
}
