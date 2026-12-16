using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TournoiDelom.Game;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>
    /// Scène « Mappool » de la vue tournoi : une carte par map, lumineuse et cerclée de la couleur de l'équipe qui l'a choisie,
    /// éteinte si elle est bannie. Une map mise dans la room devient un pick d'elle-même ; tout se corrige d'un clic.
    /// </summary>
    internal sealed class MappoolView
    {
        private const float Gap = 14, MinCardHeight = 66, TallCardHeight = 96, MaxCardHeight = 112, MaxCardWidth = 600;
        private const int MinColumns = 3, MaxColumns = 6;
        private const float SaveDelay = 1f;

        private enum Tool { PickRed, PickBlue, BanRed, BanBlue, Clear, Show, Room }

        private static readonly Tool[] TeamTools = { Tool.PickRed, Tool.PickBlue, Tool.BanRed, Tool.BanBlue, Tool.Clear, Tool.Show, Tool.Room };
        private static readonly Tool[] SoloTools = { Tool.PickRed, Tool.BanRed, Tool.Clear, Tool.Show, Tool.Room };
        private static readonly string[] TeamToolNames = { "Pick red", "Pick blue", "Ban red", "Ban blue", "Clear", "Showcase", "To room" };
        private static readonly string[] SoloToolNames = { "Pick", "Ban", "Clear", "Showcase", "To room" };
        private static readonly string[] TeamToolTips = { Help.PoolPick, Help.PoolPick, Help.PoolBan, Help.PoolBan, Help.PoolClear, Help.ShowcaseMap, Help.PoolToRoom };
        private static readonly string[] SoloToolTips = { Help.PoolPick, Help.PoolBan, Help.PoolClear, Help.ShowcaseMap, Help.PoolToRoom };

        private sealed class Card
        {
            public PoolMap Map;
            public string Title, Artist, Mapper, Label, Speed;
            /// <summary>Artiste et auteur sur une seule ligne.</summary>
            public string Credits => Artist.Length == 0 ? Mapper : Mapper.Length == 0 ? Artist : Artist + "  ·  " + Mapper;
        }

        private readonly Session _session;
        private readonly WorkshopBrowser _workshop;
        private readonly MapRoulette _roulette;
        private Mappool _pool;
        /// <summary>Copie utilisée par l'outil de debug : ses picks et ses bans ne sont jamais enregistrés.</summary>
        private bool _practice;
        private readonly PoolImages _images = new PoolImages();
        private readonly MapLibrary _maps;
        private MappoolEditor _editor;

        private Tool _tool = Tool.BanRed;
        private MapInfo _roomMap;
        private int _savedVersion;
        private float _saveAt, _resetUntil;

        private List<List<Card>> _rows = new List<List<Card>>();
        private (int Version, float Width, float Height) _layout = (-1, 0, 0);
        private int _columns;
        private readonly PickAnimation _pick = new PickAnimation();
        private int _drawnFrame = -10;

        public bool Editing { get; private set; }

        /// <summary>Une map doit être jouée dans la scène « Showcase ».</summary>
        public event Action<MapInfo> ShowRequested;

        private readonly Func<bool> _managesRoom;
        private string _speedMap;

        /// <param name="managesRoom">La rencontre est conduite depuis la vue tournoi : la vitesse prévue dans le pool s'applique à la room.</param>
        public MappoolView(Session session, MapLibrary maps, WorkshopBrowser workshop, MapRoulette roulette, Func<bool> managesRoom)
        {
            _managesRoom = managesRoom;
            _roulette = roulette;
            _session = session;
            _workshop = workshop;
            _maps = maps;
            Load();
            session.RoomChanged += () =>
            {
                if (session.IsDemo != _practice)
                {
                    Save();
                    _practice = session.IsDemo;
                    Load();
                }
                ApplySpeed();
            };
        }

        /// <summary>Vitesse prévue dans le pool, ou null si la map n'en fait pas partie.</summary>
        public float? SpeedOf(MapInfo map) => map == null ? null : _pool.Find(map)?.Speed;

        /// <summary>Une map du pool vient d'arriver dans la room, par n'importe quel chemin : l'host y met sa vitesse. Il peut encore la changer ensuite.</summary>
        private void ApplySpeed()
        {
            string key = Room?.Map?.Key;
            if (key == _speedMap) return;
            _speedMap = key;
            if (key == null || !_session.IsHost || Room.Phase != RoomPhase.Lobby || !_managesRoom()) return;
            if (!(SpeedOf(Room.Map) is float speed) || Mathf.Approximately(speed, Room.Settings.Speed)) return;
            var settings = Room.Settings.Clone();
            settings.Speed = speed;
            _session.Send(new SetSettings { Settings = settings });
            _session.Notify("Speed set to " + Theme.Speed(speed) + " by the mappool.");
        }

        private void Load()
        {
            Editing = false;
            _roomMap = null;
            _pool = Mappool.Load(Path.Combine(Main.Folder, "Mappool.json"), Main.LogError);
            if (_practice && _pool.Maps.Count < 4) AddSamples();
            _savedVersion = _pool.Version;
            _pick.Stop();
            _pool.Picked += map =>
            {
                // Rien à animer si le pool n'est pas à l'écran.
                if (Time.frameCount - _drawnFrame <= 2 && !Editing) _pick.Start(map);
            };
            _layout = (-1, 0, 0);
            _editor = new MappoolEditor(_session, _maps, _pool);
        }

        private void AddSamples()
        {
            foreach (string category in new[] { "NM", "NM", "NM", "HD", "HD", "HR", "HR", "DT", "DT", "TB" })
            {
                int number = _pool.Maps.Count + 1;
                _pool.Add(new MapInfo { Kind = MapKind.Custom, Id = "preview " + number, Title = "Preview Map " + number, Artist = "Some Artist", Author = "Mapper " + number, Hash = new string('0', 64) }, category);
            }
            _pool.Mark(_pool.Maps[0], PoolState.Picked, Team.Red);
            _pool.Mark(_pool.Maps[4], PoolState.Banned, Team.Blue);
        }

        private RoomInfo Room => _session.Room;

        public void Opened() => _images.Refresh(_pool.Maps);

        public void Close() => Editing = false;

        public void Dispose()
        {
            Save();
            _images.Dispose();
        }

        /// <summary>À appeler à chaque frame, même quand l'autre scène est affichée.</summary>
        public void Update()
        {
            if (!ReferenceEquals(Room.Map, _roomMap))
            {
                _roomMap = Room.Map; // chaque message du serveur apporte un nouvel objet : le pool vérifie si la map a changé
                _pool.Follow(_roomMap, Room.Settings.Teams);
            }
            if (_pool.Version == _savedVersion) _saveAt = Time.realtimeSinceStartup + SaveDelay;
            else if (Time.realtimeSinceStartup > _saveAt) Save();
        }

        public void Save()
        {
            if (_practice || _pool.Version == _savedVersion) return;
            _savedVersion = _pool.Version;
            try { _pool.Save(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Main.LogError(e);
                _session.Notify("The mappool could not be saved.");
            }
        }

        // ---- Dessin ----

        public void Draw(Rect area, bool interactive)
        {
            if (Editing)
            {
                _editor.Draw(area);
                return;
            }
            if (_pool.Maps.Count == 0)
            {
                if (Theme.Solid) Theme.Glass(new Rect(area.center.x - 480, area.center.y - 84, 960, 150));
                Theme.Label(new Rect(area.x, area.center.y - 60, area.width, 60), "The mappool is empty", 42, Theme.Text, true, TextAnchor.MiddleCenter);
                Theme.Label(new Rect(area.x, area.center.y, area.width, 40), "Move the mouse, then click \"Edit pool\" to add maps.", 24, Theme.Muted, false, TextAnchor.MiddleCenter);
                return;
            }
            if (Event.current.type == EventType.Repaint) _drawnFrame = Time.frameCount;
            Arrange(area);
            Rect? chosen = null;
            Card chosenCard = null;
            float height = Mathf.Min(MaxCardHeight, (area.height - Gap * (_rows.Count - 1)) / _rows.Count);
            float width = Mathf.Min(MaxCardWidth, (area.width - Gap * (_columns - 1)) / _columns);
            float y = area.center.y - (_rows.Count * (height + Gap) - Gap) / 2;
            foreach (var row in _rows)
            {
                float x = area.center.x - (row.Count * (width + Gap) - Gap) / 2;
                foreach (var card in row)
                {
                    var r = new Rect(x, y, width, height);
                    DrawCard(r, card, interactive);
                    if (_pick.Map == card.Map) (chosen, chosenCard) = (r, card);
                    else if (_pick.Open > 0) Theme.Round(r, new Color(0.02f, 0.025f, 0.06f, 0.6f * _pick.Open)); // les autres s'assombrissent
                    if (interactive && Theme.Clicked(r)) Apply(card.Map, _tool);
                    x += width + Gap;
                }
                y += height + Gap;
            }
            if (chosen is Rect from && chosenCard.Map.State == PoolState.Picked) DrawPick(from, area, chosenCard);
            else _pick.Stop(); // retirée du pool ou remise à zéro entre-temps
        }

        private void DrawPick(Rect from, Rect area, Card card)
        {
            var map = card.Map;
            bool teams = Room.Settings.Teams;
            string banner = map.Team == Team.None ? teams && map.IsTiebreaker ? "TIEBREAKER" : "PICKED"
                : (map.Team == Team.Red ? Room.Red : Room.Blue).Name.ToUpperInvariant() + " PICKS";
            var color = map.Team == Team.None ? Theme.Gold : Theme.Of(map.Team);
            var item = _images.Get(map);
            _pick.Draw(from, area.center, banner, color, card.Title, card.Artist, card.Mapper, card.Label, Theme.OfCategory(map.Category), item.Image, item.Rating);
        }

        /// <summary>Trois colonnes, davantage si les lignes deviendraient trop basses.</summary>
        private void Arrange(Rect area)
        {
            var layout = (_pool.Version, area.width, area.height);
            if (layout == _layout) return;
            _layout = layout;
            _columns = MinColumns;
            while (_columns < MaxColumns && _pool.Rows(_columns).Count * (MinCardHeight + Gap) > area.height + Gap) _columns++;
            _rows = _pool.Rows(_columns).Select(row => row.Select(m => new Card
            {
                Map = m,
                Title = MapLibrary.DisplayTitle(m.Map),
                Artist = m.Map.Kind == MapKind.Official ? "" : m.Map.Artist ?? "",
                Mapper = m.Map.Kind == MapKind.Official ? "Official level" : MapLibrary.Byline(m.Map),
                Label = _pool.LabelOf(m),
                Speed = Mathf.Approximately(m.Speed, 1) ? "" : Theme.Speed(m.Speed)
            }).ToList()).ToList();
        }

        private static string TitleOf(PoolMap m) => string.IsNullOrEmpty(m.Map.Artist) ? MapLibrary.DisplayTitle(m.Map) : m.Map.Artist + " – " + m.Map.Title;

        private void DrawCard(Rect r, Card card, bool interactive)
        {
            var map = card.Map;
            var item = _images.Get(map);
            if (Event.current.type != EventType.Repaint) return;

            bool picked = map.State == PoolState.Picked, banned = map.State == PoolState.Banned, current = map.Is(Room.Map);
            bool hover = interactive && r.Contains(Event.current.mousePosition);
            var team = map.Team != Team.None ? Theme.Of(map.Team) : picked ? Theme.Gold : Theme.Muted;
            var category = Theme.OfCategory(map.Category);

            float glow = current ? 0.75f + 0.25f * Mathf.Sin(Time.realtimeSinceStartup * 3) : 0.7f;
            Theme.Halo(r, picked ? Theme.Fade(team, glow) : new Color(0, 0, 0, 0.4f));
            Theme.Round(r, Color.Lerp(new Color(0.06f, 0.08f, 0.15f), category, 0.22f));
            if (item.Image != null) Theme.Picture(r, item.Image);
            Theme.Round(r, new Color(0.02f, 0.025f, 0.06f, banned ? 0.9f : picked ? 0.62f : hover ? 0.66f : 0.76f));

            const float tagWidth = 74;
            float tagHeight = Mathf.Min(38, r.height - 24);
            if (card.Label.Length > 0)
            {
                var tag = new Rect(r.xMax - tagWidth - 16, r.center.y - tagHeight / 2, tagWidth, tagHeight);
                Theme.Round(tag, Theme.Fade(category, banned ? 0.4f : 1));
                Theme.Label(tag, card.Label, 20, new Color(1, 1, 1, banned ? 0.4f : 1), true, TextAnchor.MiddleCenter);
            }

            // Le titre a toujours sa ligne. L'artiste aussi, si la carte est assez haute : sinon il partage celle de l'auteur.
            float x = r.x + 20, w = r.width - tagWidth - 56, alpha = banned ? 0.35f : 0.85f;
            var bright = new Color(1, 1, 1, banned ? 0.45f : 1);
            if (card.Artist.Length > 0 && card.Mapper.Length > 0 && r.height >= TallCardHeight)
            {
                Theme.Label(new Rect(x, r.center.y - 41, w, 32), card.Title, 24, bright, true);
                Theme.Label(new Rect(x, r.center.y - 9, w, 25), card.Artist, 18, Theme.Fade(Theme.Text, alpha));
                DrawDetails(new Rect(x, r.center.y + 16, w, 25), card.Mapper, item.Rating, card.Speed, current, alpha);
            }
            else
            {
                float half = Mathf.Min(34, r.height / 2 - 4);
                Theme.Label(new Rect(x, r.center.y - half, w, half), card.Title, 24, bright, true);
                DrawDetails(new Rect(x, r.center.y + 2, w, half - 4), card.Credits, item.Rating, card.Speed, current, alpha);
            }

            if (map.State == PoolState.Available)
            {
                Theme.Outline(r, new Color(1, 1, 1, hover ? 0.5f : 0.14f));
                return;
            }
            var border = Theme.Fade(team, banned ? 0.5f : 1);
            Theme.Outline(r, border);
            Theme.Outline(new Rect(r.x + 1.5f, r.y + 1.5f, r.width - 3, r.height - 3), border);
        }

        /// <summary>« artiste · map by X | ★ 7 | x1.50 | IN THE ROOM », sans les parties inconnues.</summary>
        private static void DrawDetails(Rect r, string mapper, MapRating rating, string speed, bool current, float alpha)
        {
            const string inRoom = "IN THE ROOM";
            const float gap = 12;
            float x = r.x, reserved = (rating.IsKnown ? gap * 2 + Theme.RatingWidth(rating, 18) : 0) + (speed.Length > 0 ? gap * 2 + Theme.TextWidth(speed, 18, true) + 1 : 0) + (current ? gap * 2 + Theme.TextWidth(inRoom, 16, true) : 0);
            void Separate()
            {
                if (x == r.x) return;
                Theme.Fill(new Rect(Mathf.Round(x + gap) - 1, r.center.y - 8, 2, 16), new Color(1, 1, 1, 0.3f * alpha));
                x += gap * 2;
            }
            if (mapper.Length > 0)
            {
                float width = Mathf.Min(Theme.TextWidth(mapper, 18) + 1, r.width - reserved);
                Theme.Label(new Rect(x, r.y, width, r.height), mapper, 18, Theme.Fade(Theme.Text, alpha));
                x += width;
            }
            if (rating.IsKnown)
            {
                Separate();
                Theme.Rating(new Rect(x, r.y, r.xMax - x, r.height), rating, 18, alpha);
                x += Theme.RatingWidth(rating, 18);
            }
            if (speed.Length > 0)
            {
                Separate();
                float width = Theme.TextWidth(speed, 18, true) + 1;
                Theme.Label(new Rect(x, r.y, width, r.height), speed, 18, Theme.Fade(Theme.Ice, alpha), true);
                x += width;
            }
            if (!current) return;
            Separate();
            Theme.Label(new Rect(x, r.y, r.xMax - x, r.height), inRoom, 16, Theme.Fade(Theme.Gold, alpha), true);
        }

        // ---- Réglages ----

        public void DrawControls(Rect r)
        {
            float x = r.xMax;
            if (Theme.Button(new Rect(x -= 130, r.y, 130, r.height), Editing ? "Done" : "Edit pool", Editing ? Theme.Good : Theme.Line, true, 19))
                ToggleEditing();
            if (Editing) return;

            bool confirm = Time.realtimeSinceStartup < _resetUntil;
            var reset = new Rect(x -= 130, r.y, 120, r.height);
            Theme.Tip(reset, Help.PoolReset);
            if (Theme.Button(reset, confirm ? "Sure?" : "Reset all", confirm ? Theme.Bad : Theme.Line, _pool.Maps.Count > 0, 19))
            {
                if (confirm) ResetPool();
                _resetUntil = confirm ? 0 : Time.realtimeSinceStartup + 3;
            }

            if (_session.IsHost)
            {
                var surprise = new Rect(x -= 130, r.y, 120, r.height);
                Theme.Tip(surprise, Help.PoolRoulette);
                if (Theme.Button(surprise, "Surprise!", Theme.Fire, CanPutInRoom, 19)) Spin();
            }

            bool teams = Room.Settings.Teams;
            if (teams)
            {
                var next = new Rect(x -= 190, r.y, 180, r.height);
                Theme.Tip(next, Help.NextPick);
                if (Theme.Button(next, "Next pick: " + (_pool.NextPick == Team.Red ? "red" : "blue"), Theme.Of(_pool.NextPick), true, 18))
                    FlipNextPick();
            }

            var tools = teams ? TeamTools : SoloTools;
            // Seul l'host peut changer la map de la room : c'est le dernier outil, retiré aux autres.
            int count = _session.IsHost ? tools.Length : tools.Length - 1;
            int selected = Array.IndexOf(tools, _tool, 0, count);
            if (selected < 0) selected = 0;
            var area = new Rect(r.x, r.y, Mathf.Min(count * 118, x - 10 - r.x), r.height);
            selected = Theme.Segments(area, teams ? TeamToolNames : SoloToolNames, selected, true, 18, teams ? TeamToolTips : SoloToolTips, count);
            _tool = tools[selected];
            if (_tool == Tool.Room) DrawDownload(new Rect(r.x, r.y - 54, r.width, 36));
        }

        private void DrawDownload(Rect r)
        {
            bool pending = _workshop.Pending != null;
            string text = DownloadText ?? _workshop.Error;
            if (string.IsNullOrEmpty(text)) return;
            Theme.Round(r, Theme.Fade(Theme.Panel, 0.85f));
            Theme.Label(r, text, 20, pending ? Theme.Ice : Theme.Bad, true, TextAnchor.MiddleCenter);
        }

        // ---- Commandes, aussi utilisées par la fenêtre de stream ----

        public Team NextPick => _pool.NextPick;
        /// <summary>L'host peut changer la map de la room, à la main ou par la roulette.</summary>
        public bool CanPutInRoom => _session.IsHost && Room.Phase == RoomPhase.Lobby && !_roulette.IsBusy && _workshop.Pending == null;
        /// <summary>Téléchargement en cours pour la room, ou null.</summary>
        public string DownloadText => _workshop.Pending == null ? null
            : "Downloading " + _workshop.Pending.Title + "  " + Mathf.FloorToInt(_workshop.PendingProgress * 100) + "%";

        public void ToggleEditing()
        {
            Editing = !Editing;
            if (Editing) _editor.Opened();
            else Opened();
        }

        public void ResetPool() => _pool.Reset();

        public void FlipNextPick() => _pool.SetNextPick(_pool.NextPick == Team.Red ? Team.Blue : Team.Red);

        /// <summary>Lance la roulette parmi les maps encore disponibles du pool.</summary>
        public void Spin()
        {
            var maps = _pool.Maps.Where(m => m.State == PoolState.Available && !m.IsTiebreaker).Select(m => m.Map).ToList();
            if (maps.Count < 2) _session.Notify("The roulette needs at least two available maps in the mappool.");
            else _roulette.Spin(maps);
        }

        /// <summary>Maps du pool, catégorie par catégorie.</summary>
        public IEnumerable<PoolMap> Ordered => _pool.Maps.GroupBy(m => m.Category.Trim(), StringComparer.OrdinalIgnoreCase).SelectMany(g => g);
        /// <summary>Change avec le pool ou son contenu.</summary>
        public (object Pool, int Version) Version => (_pool, _pool.Version);
        public string LabelOf(PoolMap map) => _pool.LabelOf(map);

        public object Describe() => Ordered.Select(m => new
        {
            id = m.Uid,
            title = TitleOf(m),
            label = _pool.LabelOf(m),
            color = "#" + ColorUtility.ToHtmlStringRGB(Theme.OfCategory(m.Category)),
            state = m.State.ToString(),
            team = m.Team.ToString(),
            speed = Mathf.Approximately(m.Speed, 1) ? null : Theme.Speed(m.Speed),
            current = m.Is(Room.Map)
        }).ToList();

        public void Act(string uid, string tool)
        {
            var map = _pool.Maps.Find(m => m.Uid == uid);
            if (map != null && Enum.TryParse(tool, out Tool parsed) && Enum.IsDefined(typeof(Tool), parsed)) Apply(map, parsed);
        }

        private void Apply(PoolMap map, Tool tool)
        {
            bool teams = Room.Settings.Teams;
            switch (tool)
            {
                case Tool.PickRed: _pool.Mark(map, PoolState.Picked, teams ? Team.Red : Team.None); break;
                case Tool.PickBlue: _pool.Mark(map, PoolState.Picked, Team.Blue); break;
                case Tool.BanRed: _pool.Mark(map, PoolState.Banned, teams ? Team.Red : Team.None); break;
                case Tool.BanBlue: _pool.Mark(map, PoolState.Banned, Team.Blue); break;
                case Tool.Clear: _pool.Mark(map, PoolState.Available, Team.None); break;
                case Tool.Show: ShowRequested?.Invoke(map.Map); break;
                case Tool.Room: if (CanPutInRoom) _workshop.PutInRoom(map.Map); break;
            }
        }
    }
}
