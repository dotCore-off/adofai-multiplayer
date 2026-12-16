using System;
using System.Collections.Generic;

namespace TournoiDelom.Game
{
    /// <summary>
    /// Difficulty given by the author, out of 10. Before the download only a range is known, from the tag ("Easy", "Tough"…) that the game adds to
    /// the maps published on the Workshop.
    /// </summary>
    public readonly struct MapRating
    {
        public readonly int Min, Max;

        public MapRating(int min, int max)
        {
            Min = min;
            Max = max;
        }

        public static MapRating Exact(int difficulty) => difficulty <= 0 ? default : new MapRating(Math.Min(difficulty, 10), Math.Min(difficulty, 10));

        public bool IsKnown => Min > 0;
        public bool IsExact => Min == Max;
        public string Text => !IsKnown ? "" : IsExact ? Min.ToString() : Min + "–" + Max;

        /// <summary>Authors also add their own tags, sometimes contradictory: when in doubt, say nothing. "Normal" is the old name of "Medium".</summary>
        public static MapRating FromTags(IEnumerable<string> tags)
        {
            var found = default(MapRating);
            foreach (string tag in tags ?? Array.Empty<string>())
            {
                MapRating rating;
                switch (tag.Trim().ToLowerInvariant())
                {
                    case "easy": rating = new MapRating(1, 3); break;
                    case "normal":
                    case "medium": rating = new MapRating(4, 6); break;
                    case "tough": rating = new MapRating(7, 9); break;
                    case "very tough": rating = Exact(10); break;
                    default: continue;
                }
                if (found.IsKnown && found.Min != rating.Min) return default;
                found = rating;
            }
            return found;
        }
    }
}
