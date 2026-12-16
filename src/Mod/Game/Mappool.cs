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
        /// <summary>Étiquette libre : NM, HD, TB… Les maps d'une même catégorie sont affichées ensemble.</summary>
        public string Category = "";
        /// <summary>Image du Workshop, utile tant que la map n'est pas installée.</summary>
        public string PreviewUrl;
        /// <summary>Difficulté d'après le Workshop, utile elle aussi avant l'installation. 0 = inconnue.</summary>
        public int MinDifficulty, MaxDifficulty;
        /// <summary>Vitesse à laquelle la map se joue, appliquée à la room quand elle y est mise.</summary>
        public float Speed = 1;
        public PoolState State;
        /// <summary>Équipe qui a choisi ou banni la map, None sans équipes.</summary>
        public Team Team;

        /// <summary>Identifie la map dans le pool, quelle que soit sa version.</summary>
        [JsonIgnore]
        public string Uid => Map.WorkshopId != 0 ? "w" + Map.WorkshopId : Map.Kind + Map.Id;

        [JsonIgnore]
        public MapRating Rating => new MapRating(MinDifficulty, MaxDifficulty);

        /// <summary>La map décisive n'est choisie par aucune équipe.</summary>
        [JsonIgnore]
        public bool IsTiebreaker => Category.StartsWith("TB", StringComparison.OrdinalIgnoreCase);

        /// <summary>Même map, quelle que soit sa version : le pool peut avoir été préparé avant une mise à jour.</summary>
        public bool Is(MapInfo other)
        {
            if (other == null || other.Kind != Map.Kind) return false;
            return Map.WorkshopId != 0 || other.WorkshopId != 0 ? Map.WorkshopId == other.WorkshopId : Map.Id == other.Id;
        }
    }

    /// <summary>
    /// Maps d'un tournoi, avec les picks et les bans. Local à chaque spectateur et enregistré dans un fichier, pour survivre
    /// à un redémarrage du jeu. Une map mise dans la room est marquée « pick » toute seule.
    /// </summary>
    public sealed class Mappool
    {
        public const int CategoryMaxLength = 6;

        private string _path, _followed;

        [JsonProperty]
        public List<PoolMap> Maps { get; private set; } = new List<PoolMap>();
        /// <summary>Équipe à qui revient le prochain pick automatique.</summary>
        [JsonProperty]
        public Team NextPick { get; private set; } = Team.Red;

        /// <summary>Change à chaque modification : permet aux vues de garder leur mise en page entre deux images.</summary>
        [JsonIgnore]
        public int Version { get; private set; }

        /// <summary>Une map vient d'être choisie, à la main ou en arrivant dans la room.</summary>
        public event Action<PoolMap> Picked;

        /// <summary>Un fichier illisible est mis de côté et non écrasé : il peut avoir été écrit à la main.</summary>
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

        /// <exception cref="IOException">Le fichier n'a pas pu être écrit.</exception>
        public void Save() => File.WriteAllText(_path, JsonConvert.SerializeObject(this, Formatting.Indented));

        // ---- Picks et bans ----

        public PoolMap Find(MapInfo map) => Maps.Find(m => m.Is(map));

        /// <summary>À appeler à chaque changement de la room. Vrai si une map vient d'être marquée « pick ».</summary>
        public bool Follow(MapInfo map, bool teams)
        {
            // Seule une nouvelle map compte : après une remise à zéro, celle qui est déjà là ne redevient pas un pick.
            if (map?.Key == _followed) return false;
            _followed = map?.Key;
            var entry = map == null ? null : Find(map);
            if (entry == null) return false;
            entry.Map = map; // titre et version exacts, inconnus d'une map ajoutée depuis le Workshop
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

        // ---- Composition ----

        /// <summary>Faux si la map est déjà dans le pool.</summary>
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

        /// <summary>Lignes à afficher : chaque catégorie commence une nouvelle ligne, dans l'ordre où elle apparaît dans le pool.</summary>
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

        /// <summary>« NM2 » : catégorie et rang, ou la catégorie seule si elle n'a qu'une map.</summary>
        public string LabelOf(PoolMap map)
        {
            string category = map.Category.Trim().ToUpperInvariant();
            if (category.Length == 0) return "";
            var group = Maps.Where(m => string.Equals(m.Category.Trim(), category, StringComparison.OrdinalIgnoreCase)).ToList();
            return group.Count == 1 ? category : category + (group.IndexOf(map) + 1);
        }
    }
}
