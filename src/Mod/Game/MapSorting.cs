using System;
using System.Collections.Generic;
using System.Linq;

namespace TournoiDelom.Game
{
    /// <summary>Standard keeps the order received: that of the game or of the Workshop.</summary>
    public enum MapOrder { Standard, Title, Artist, Easiest, Hardest, Newest }

    public static class MapSorting
    {
        /// <summary>Difficulty ranges of the Workshop tags. The first one filters nothing.</summary>
        public static readonly string[] Levels = { "Any", "1–3", "4–6", "7–9", "10" };

        /// <summary>An unrated map only shows up without a filter.</summary>
        public static bool Matches(MapRating rating, int level) =>
            level == 0 || (rating.IsKnown && (rating.Min <= 3 ? 1 : rating.Min <= 6 ? 2 : rating.Min <= 9 ? 3 : 4) == level);

        /// <summary>Ties are in alphabetical order, and unrated maps always come last.</summary>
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
