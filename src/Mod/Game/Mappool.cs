using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using TournoiDelom.Protocol;

namespace TournoiDelom.Game
{
    public enum PoolState { Available, Picked, Banned }

    public sealed class PoolMap
    {
        public MapInfo Map;
        /// <summary>Free label: NM, HD, TB… Maps of the same category are shown together.</summary>
        public string Category = "";
        /// <summary>Workshop picture, used until the map is installed.</summary>
        public string PreviewUrl;
        /// <summary>From the Workshop, used until the map is installed. 0 = unknown.</summary>
        public int MinDifficulty, MaxDifficulty;
        /// <summary>Speed the map is played at, applied to the room when the map is put there.</summary>
        public float Speed = 1;
        public PoolState State;
        /// <summary>Team that picked or banned the map, None without teams.</summary>
        public Team Team;

        /// <summary>Identifies the map in the pool, whatever its version.</summary>
        [JsonIgnore]
        public string Uid => Map.WorkshopId != 0 ? "w" + Map.WorkshopId : Map.Kind + Map.Id;

        [JsonIgnore]
        public MapRating Rating => new MapRating(MinDifficulty, MaxDifficulty);

        /// <summary>The deciding map is picked by no team.</summary>
        [JsonIgnore]
        public bool IsTiebreaker => Category.StartsWith("TB", StringComparison.OrdinalIgnoreCase);

        /// <summary>Same map, whatever its version: the pool may have been prepared before an update.</summary>
        public bool Is(MapInfo other)
        {
            if (other == null || other.Kind != Map.Kind) return false;
            return Map.WorkshopId != 0 || other.WorkshopId != 0 ? Map.WorkshopId == other.WorkshopId : Map.Id == other.Id;
        }
    }

    /// <summary>
    /// Maps of a tournament, with their picks and bans. Local to each spectator, and saved to survive a restart of the game. A map put in the room is
    /// marked as picked by itself.
    /// </summary>
    public sealed class Mappool
    {
        public const int CategoryMaxLength = 6;

        private string _path, _followed;

        [JsonProperty]
        public List<PoolMap> Maps { get; private set; } = new List<PoolMap>();
        /// <summary>Team that gets the next automatic pick.</summary>
        [JsonProperty]
        public Team NextPick { get; private set; } = Team.Red;

        /// <summary>Changes with every edit, so that views can keep their layout between two frames.</summary>
        [JsonIgnore]
        public int Version { get; private set; }

        /// <summary>A map was just picked, by hand or by entering the room.</summary>
        public event Action<PoolMap> Picked;

        /// <summary>An unreadable file is set aside rather than overwritten: it may have been written by hand.</summary>
        public static Mappool Load(string path, Action<Exception> onError)
        {
            Mappool pool = null;
            try
            {
                if (File.Exists(path)) pool = JsonConvert.DeserializeObject<Mappool>(File.ReadAllText(path));
                if (pool != null) (pool.Maps = pool.Maps ?? new List<PoolMap>()).RemoveAll(m => m?.Map?.Id == null);
            }
            catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException)
            {
                onError(e);
                try { File.Copy(path, path + ".invalid", overwrite: true); }
                catch (Exception copy) when (copy is IOException || copy is UnauthorizedAccessException) { onError(copy); }
            }
            pool = pool ?? new Mappool();
            foreach (var map in pool.Maps)
            {
                map.Category = map.Category ?? "";
                map.Speed = ValidSpeed(map.Speed);
            }
            pool._path = path;
            return pool;
        }

        public void Save() => File.WriteAllText(_path, JsonConvert.SerializeObject(this, Formatting.Indented));

        // ---- Picks and bans ----

        public PoolMap Find(MapInfo map) => Maps.Find(m => m.Is(map));

        /// <summary>To call whenever the room changes. True if a map was just marked as picked.</summary>
        public bool Follow(MapInfo map, bool teams)
        {
            // Only a new map counts: after a reset, the one already there isn't picked again.
            if (map?.Key == _followed) return false;
            _followed = map?.Key;
            var entry = map == null ? null : Find(map);
            if (entry == null) return false;
            entry.Map = map; // exact title and version, unknown for a map added from the Workshop
            Version++;
            if (entry.State == PoolState.Picked) return false;
            Mark(entry, PoolState.Picked, teams && !entry.IsTiebreaker ? NextPick : Team.None);
            return true;
        }

        public void Mark(PoolMap map, PoolState state, Team team)
        {
            bool picked = state == PoolState.Picked && map.State != PoolState.Picked;
            map.State = state;
            map.Team = state == PoolState.Available ? Team.None : team;
            if (state == PoolState.Picked && team != Team.None) NextPick = team == Team.Red ? Team.Blue : Team.Red;
            Version++;
            if (picked) Picked?.Invoke(map);
        }

        public void SetNextPick(Team team)
        {
            NextPick = team;
            Version++;
        }

        public void Reset()
        {
            foreach (var map in Maps) Mark(map, PoolState.Available, Team.None);
        }

        // ---- Content ----

        /// <summary>False if the map is already in the pool.</summary>
        public bool Add(MapInfo map, string category, string previewUrl = null, MapRating rating = default)
        {
            if (Find(map) != null) return false;
            category = category.Trim();
            int last = Maps.FindLastIndex(m => m.Category == category);
            Maps.Insert(last < 0 ? Maps.Count : last + 1, new PoolMap
            {
                Map = map, Category = category, PreviewUrl = previewUrl, MinDifficulty = rating.Min, MaxDifficulty = rating.Max
            });
            Version++;
            return true;
        }

        public void Remove(PoolMap map)
        {
            Maps.Remove(map);
            Version++;
        }

        public void Move(int index, int delta)
        {
            int to = index + delta;
            if (to < 0 || to >= Maps.Count) return;
            (Maps[index], Maps[to]) = (Maps[to], Maps[index]);
            Version++;
        }

        public void SetCategory(PoolMap map, string category)
        {
            map.Category = category;
            Version++;
        }

        public void SetSpeed(PoolMap map, float speed)
        {
            map.Speed = ValidSpeed(speed);
            Version++;
        }

        private static float ValidSpeed(float speed) =>
            float.IsNaN(speed) || speed <= 0 ? 1 : (float)Math.Round(Math.Max(ProtocolInfo.MinSpeed, Math.Min(ProtocolInfo.MaxSpeed, speed)), 2);

        /// <summary>Rows to display: each category starts a new one, in the order of the pool.</summary>
        public List<List<PoolMap>> Rows(int columns)
        {
            var rows = new List<List<PoolMap>>();
            foreach (var group in Maps.GroupBy(m => m.Category.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                var maps = group.ToList();
                for (int i = 0; i < maps.Count; i += columns) rows.Add(maps.GetRange(i, Math.Min(columns, maps.Count - i)));
            }
            return rows;
        }

        /// <summary>"NM2": category and rank, or the category alone if it has a single map.</summary>
        public string LabelOf(PoolMap map)
        {
            string category = map.Category.Trim().ToUpperInvariant();
            if (category.Length == 0) return "";
            var group = Maps.Where(m => string.Equals(m.Category.Trim(), category, StringComparison.OrdinalIgnoreCase)).ToList();
            return group.Count == 1 ? category : category + (group.IndexOf(map) + 1);
        }
    }
}
