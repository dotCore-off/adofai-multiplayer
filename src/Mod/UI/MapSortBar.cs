using System;
using System.Collections.Generic;
using TournoiDelom.Game;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>"Sort by / Difficulty" line above the map lists, and the resulting lists.</summary>
    internal sealed class MapSortBar
    {
        private const float Line = 44, Gap = 8, OneLineWidth = 1250;

        private static readonly MapOrder[] InstalledOrders = { MapOrder.Title, MapOrder.Artist, MapOrder.Easiest, MapOrder.Hardest, MapOrder.Newest };
        private static readonly string[] InstalledNames = { "A–Z", "Artist", "Easiest", "Hardest", "Newest" };
        private static readonly MapOrder[] OfficialOrders = { MapOrder.Standard, MapOrder.Title, MapOrder.Easiest, MapOrder.Hardest };
        private static readonly string[] OfficialNames = { "Game order", "A–Z", "Easiest", "Hardest" };
        // Steam can only sort in three ways; the next ones sort what is already loaded.
        private static readonly MapOrder[] LoadedOrders = { MapOrder.Title, MapOrder.Easiest, MapOrder.Hardest };
        private static readonly string[] WorkshopNames = { "Trending", "Popular", "Newest", "A–Z", "Easiest", "Hardest" };
        private static readonly string[] FoundNames = { "Best match", "A–Z", "Easiest", "Hardest" };

        private readonly MapLibrary _maps;
        private MapOrder _installed = MapOrder.Title, _official = MapOrder.Standard, _loaded = MapOrder.Standard;

        // Lists kept between frames: OnGUI runs several times per frame.
        private List<MapInfo> _local = new List<MapInfo>();
        private (List<MapInfo>, MapKind, string, MapOrder, int) _localKey;
        private List<WorkshopMap> _online = new List<WorkshopMap>();
        private (WorkshopBrowser, int, MapOrder, List<MapInfo>) _onlineKey;

        public MapSortBar(MapLibrary maps) { _maps = maps; }

        /// <summary>Sort requested from Steam.</summary>
        public WorkshopSort Sort { get; private set; }
        /// <summary>Difficulty range (see <see cref="MapSorting.Levels"/>).</summary>
        public int Level { get; private set; }

        /// <summary>A single line if there is room.</summary>
        public static float Height(float width) => width >= OneLineWidth ? Line : 2 * Line + Gap;

        /// <summary>True if a setting just changed.</summary>
        public bool DrawLocal(Rect r, MapKind kind)
        {
            bool official = kind == MapKind.Official;
            var orders = official ? OfficialOrders : InstalledOrders;
            var current = official ? _official : _installed;
            var order = orders[DrawOrder(r, official ? OfficialNames : InstalledNames, Array.IndexOf(orders, current), null)];
            if (official) _official = order;
            else _installed = order;
            return DrawLevel(r) | order != current;
        }

        /// <summary>True if Steam must be asked again.</summary>
        /// <param name="text">A text search is sorted by relevance: Steam's other sorts don't apply to it.</param>
        public bool DrawWorkshop(Rect r, bool text)
        {
            var names = text ? FoundNames : WorkshopNames;
            int remote = names.Length - LoadedOrders.Length, loaded = Array.IndexOf(LoadedOrders, _loaded);
            int selected = loaded >= 0 ? remote + loaded : text ? 0 : (int)Sort;
            var tips = new string[names.Length];
            for (int i = remote; i < names.Length; i++) tips[i] = Help.SortLoaded;
            int picked = DrawOrder(r, names, selected, tips);
            bool again = false;
            if (picked != selected)
            {
                _loaded = picked >= remote ? LoadedOrders[picked - remote] : MapOrder.Standard;
                if (picked < remote && !text && (WorkshopSort)picked != Sort)
                {
                    Sort = (WorkshopSort)picked;
                    again = true;
                }
            }
            return DrawLevel(r) | again;
        }

        private static int DrawOrder(Rect r, string[] names, int selected, string[] tips)
        {
            const float label = 84;
            float width = r.width >= OneLineWidth ? Mathf.Min(names.Length * 128, r.width * 0.6f - label) : r.width - label;
            Theme.Label(new Rect(r.x, r.y, label, Line), "Sort by", 19, Theme.Muted);
            return Theme.Segments(new Rect(r.x + label, r.y, width, Line), names, selected, true, 18, tips);
        }

        private bool DrawLevel(Rect r)
        {
            const float label = 100;
            bool oneLine = r.width >= OneLineWidth;
            float width = oneLine ? Mathf.Min(MapSorting.Levels.Length * 78, r.width * 0.36f - label) : r.width - label;
            float x = oneLine ? r.xMax - width - label : r.x, y = oneLine ? r.y : r.y + Line + Gap;
            Theme.HelpLabel(new Rect(x, y, label - 4, Line), "Difficulty", Help.LevelFilter, 19);
            int level = Theme.Segments(new Rect(x + label, y, width, Line), MapSorting.Levels, Level, true, 18);
            if (level == Level) return false;
            Level = level;
            return true;
        }

        // ---- Lists ----

        public List<MapInfo> Local(MapKind kind, string filter)
        {
            var order = kind == MapKind.Official ? _official : _installed;
            var key = (_maps.Maps, kind, filter, order, Level);
            if (key.Equals(_localKey)) return _local;
            _localKey = key;
            var maps = MapLibrary.Filter(_maps.Maps, kind, filter).FindAll(m => MapSorting.Matches(_maps.RatingOf(m), Level));
            return _local = MapSorting.Sort(maps, order, m => m.Title ?? "", _maps.RatingOf, m => m.Artist ?? "", _maps.AddedAt);
        }

        public List<WorkshopMap> Online(WorkshopBrowser workshop)
        {
            var key = (workshop, workshop.Version, _loaded, _maps.Maps); // the exact rating comes with the installation
            if (key.Equals(_onlineKey)) return _online;
            _onlineKey = key;
            return _online = MapSorting.Sort(workshop.Maps, _loaded, m => m.Title ?? "", _maps.RatingOf);
        }
    }
}
