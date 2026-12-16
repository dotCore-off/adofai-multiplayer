using System;
using System.Collections.Generic;
using System.Linq;
using TournoiDelom.Game;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>Composition du mappool : maps à ajouter à gauche, contenu du pool à droite.</summary>
    internal sealed class MappoolEditor
    {
        private const float RowHeight = 66, RatingWidth = 76, SpeedWidth = 146;

        private enum Tab { Installed, Official, Workshop }
        private static readonly string[] TabNames = { "Installed", "Official", "Workshop" };

        private readonly Session _session;
        private readonly MapLibrary _maps;
        private readonly Mappool _pool;
        // Recherche indépendante de celle de la room : composer le pool n'y change rien.
        private readonly WorkshopBrowser _workshop;
        private readonly Thumbnails _thumbnails = new Thumbnails();

        private Tab _tab;
        private string _filter = "", _query = "", _category = "NM";
        private Vector2 _sourceScroll, _poolScroll;
        private readonly MapSortBar _order;

        public MappoolEditor(Session session, MapLibrary maps, Mappool pool)
        {
            _session = session;
            _maps = maps;
            _pool = pool;
            _workshop = new WorkshopBrowser(session, maps);
            _order = new MapSortBar(maps);
        }

        public void Opened() => _maps.Refresh();

        public void Draw(Rect area)
        {
            float half = (area.width - 24) / 2;
            DrawSources(new Rect(area.x, area.y, half, area.height));
            DrawPool(new Rect(area.xMax - half, area.y, half, area.height));
        }

        // ---- Maps à ajouter ----

        private void DrawSources(Rect r)
        {
            Theme.Glass(r);
            float x = r.x + 20, w = r.width - 40;
            var tab = (Tab)Theme.Segments(new Rect(x, r.y + 18, w - 250, 48), TabNames, (int)_tab, true, 19);
            if (tab != _tab)
            {
                _tab = tab;
                _sourceScroll = Vector2.zero;
            }
            var category = new Rect(r.xMax - 140, r.y + 18, 120, 48);
            Theme.HelpLabel(new Rect(category.x - 105, category.y, 100, 48), "Add as", Help.PoolCategory, 20);
            _category = Theme.Field(category, "poolnew", _category, Mappool.CategoryMaxLength, "NM").ToUpperInvariant();

            var field = new Rect(x, r.y + 80, w, 48);
            var bar = new Rect(x, r.y + 138, w, MapSortBar.Height(w));
            var list = Rect.MinMaxRect(x, bar.yMax + 14, x + w, r.yMax - 20);
            if (_tab == Tab.Workshop) DrawWorkshop(field, bar, list);
            else DrawInstalled(field, bar, list);
        }

        private void DrawInstalled(Rect field, Rect bar, Rect list)
        {
            string filter = Theme.Field(field, "poolfilter", _filter, 60, "Search a title, an artist, an author");
            var kind = _tab == Tab.Official ? MapKind.Official : MapKind.Custom;
            if (_order.DrawLocal(bar, kind) || filter != _filter) _sourceScroll = Vector2.zero;
            _filter = filter;
            var maps = _order.Local(kind, _filter);
            if (maps.Count == 0)
            {
                Theme.Label(list, _maps.IsScanning ? "Reading installed maps…" : "No map found.", 22, Theme.Muted, false, TextAnchor.MiddleCenter);
                return;
            }
            BeginList(list, maps.Count, 0, out float width, out int first, out int last);
            for (int i = first; i <= last; i++)
            {
                var map = maps[i];
                DrawSource(new Rect(0, i * RowHeight, width, RowHeight - 8), 16, RoomView.Subtitle(map), map, null, _maps.RatingOf(map));
            }
            GUI.EndScrollView();
        }

        private void DrawWorkshop(Rect field, Rect bar, Rect list)
        {
            var e = Event.current;
            // Lu avant le champ de texte, qui sinon consommerait la touche.
            bool search = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && GUI.GetNameOfFocusedControl() == "poolworkshop";
            if (search) e.Use();
            _query = Theme.Field(new Rect(field.x, field.y, field.width - 130, field.height), "poolworkshop", _query, 200, "Search, or paste a Workshop link");
            search |= Theme.Button(new Rect(field.xMax - 118, field.y, 118, field.height), "Search", Theme.Ice, true, 20);
            search |= _order.DrawWorkshop(bar, _query.Trim().Length > 0);
            if (search || !_workshop.HasSearched)
            {
                _sourceScroll = Vector2.zero;
                _workshop.Search(_query, _order.Sort, _order.Level);
            }

            var maps = _order.Online(_workshop);
            if (maps.Count == 0)
            {
                bool failed = !_workshop.IsLoading && _workshop.Error != null;
                Theme.Label(list, _workshop.IsLoading ? "Searching…" : _workshop.Error ?? "No map found.", 22, failed ? Theme.Bad : Theme.Muted, false, TextAnchor.MiddleCenter);
                return;
            }
            float footer = _workshop.HasMore || _workshop.IsLoading ? 60 : 0;
            BeginList(list, maps.Count, footer, out float width, out int first, out int last);
            for (int i = first; i <= last; i++)
            {
                var map = maps[i];
                var row = new Rect(0, i * RowHeight, width, RowHeight - 8);
                var info = new MapInfo { Kind = MapKind.Custom, Id = map.Id.ToString(), Title = map.Title, Author = map.Author, WorkshopId = map.Id, Hash = "" };
                DrawSource(row, 104, map.Author.Length > 0 ? "by " + map.Author : "", info, map.PreviewUrl, _maps.RatingOf(map));
                var image = new Rect(row.x + 8, row.y + 6, 82, row.height - 12);
                var thumbnail = _thumbnails.Get(map.PreviewUrl);
                if (thumbnail == null) Theme.Fill(image, Theme.Line);
                else GUI.DrawTexture(image, thumbnail, ScaleMode.ScaleAndCrop);
            }
            if (footer > 0 && Theme.Button(new Rect(width / 2 - 120, maps.Count * RowHeight + 6, 240, 46), _workshop.IsLoading ? "Loading…" : "Load more", Theme.Line, !_workshop.IsLoading, 20))
                _workshop.LoadMore(_query, _order.Sort, _order.Level);
            GUI.EndScrollView();
        }

        /// <summary>Ouvre une zone défilante et donne les lignes visibles : une bibliothèque peut contenir des milliers de maps.</summary>
        private void BeginList(Rect r, int count, float footer, out float width, out int first, out int last)
        {
            width = r.width;
            Theme.BeginList(r, ref _sourceScroll, count * RowHeight - 8 + footer);
            first = Mathf.Max(0, Mathf.FloorToInt(_sourceScroll.y / RowHeight));
            last = Mathf.Min(count - 1, Mathf.CeilToInt((_sourceScroll.y + r.height) / RowHeight));
        }

        private void DrawSource(Rect row, float indent, string details, MapInfo map, string preview, MapRating rating)
        {
            Theme.Round(row, row.Contains(Event.current.mousePosition) ? Theme.Hover : Theme.Well);
            DrawTitle(new Rect(row.x + indent, row.y, row.width - indent - 130 - RatingWidth, row.height), map.Title, details);
            Theme.Rating(new Rect(row.xMax - 112 - RatingWidth, row.y, RatingWidth, row.height), rating);
            bool added = _pool.Find(map) != null;
            if (Theme.Button(new Rect(row.xMax - 112, row.y + 9, 102, row.height - 18), added ? "Added" : "Add", Theme.Ice, !added, 18))
                _pool.Add(map, _category, preview, rating);
        }

        private static void DrawTitle(Rect r, string title, string details)
        {
            Theme.Label(new Rect(r.x, r.y + 4, r.width, 30), title, 21, Theme.Text, true);
            Theme.Label(new Rect(r.x, r.y + 31, r.width, 22), details, 16, Theme.Muted);
        }

        // ---- Contenu du pool ----

        private void DrawPool(Rect r)
        {
            Theme.Glass(r);
            int count = _pool.Maps.Count;
            Theme.Label(new Rect(r.x + 24, r.y + 18, r.width - 300, 48), "Mappool  ·  " + count + (count == 1 ? " map" : " maps"), 26, Theme.Text, true);
            var current = _session.Room.Map;
            if (Theme.Button(new Rect(r.xMax - 260, r.y + 18, 240, 48), "Add the room's map", Theme.Line, current != null && _pool.Find(current) == null, 19))
                _pool.Add(current, _category);

            var list = new Rect(r.x + 20, r.y + 80, r.width - 40, r.height - 100);
            if (count == 0)
            {
                Theme.Label(list, "Add maps from the list on the left.", 22, Theme.Muted, false, TextAnchor.MiddleCenter);
                return;
            }
            float width = list.width;
            PoolMap removed = null;
            int moved = 0, delta = 0;
            Theme.BeginList(list, ref _poolScroll, count * RowHeight - 8);
            for (int i = 0; i < _pool.Maps.Count; i++)
            {
                var entry = _pool.Maps[i];
                var row = new Rect(0, i * RowHeight, width, RowHeight - 8);
                float y = row.y + 9, height = row.height - 18;
                Theme.Round(row, Theme.Well);
                Theme.Fill(new Rect(row.x + 10, y, 5, height), Theme.OfCategory(entry.Category));
                string category = Theme.Field(new Rect(row.x + 24, y, 112, height), "poolcat" + i, entry.Category, Mappool.CategoryMaxLength, "Mod").ToUpperInvariant();
                if (category != entry.Category) _pool.SetCategory(entry, category);
                DrawTitle(new Rect(row.x + 152, row.y, row.width - 152 - 180 - RatingWidth - SpeedWidth, row.height), entry.Map.Title, RoomView.Subtitle(entry.Map));
                var speed = new Rect(row.xMax - 172 - RatingWidth - SpeedWidth, y, SpeedWidth, height);
                Theme.Tip(speed, Help.PoolSpeed);
                int step = Theme.Stepper(speed, Theme.Speed(entry.Speed), entry.Speed > ProtocolInfo.MinSpeed + 0.001f, entry.Speed < ProtocolInfo.MaxSpeed - 0.001f);
                if (step != 0) _pool.SetSpeed(entry, entry.Speed + step * 0.05f);
                var rating = _maps.RatingOf(entry.Map);
                Theme.Rating(new Rect(row.xMax - 160 - RatingWidth, row.y, RatingWidth, row.height), rating.IsKnown ? rating : entry.Rating);

                float x = row.xMax - 160;
                if (Theme.IconButton(new Rect(x, y, 44, height), Theme.Symbol.Up, Theme.Line, i > 0)) (moved, delta) = (i, -1);
                if (Theme.IconButton(new Rect(x + 50, y, 44, height), Theme.Symbol.Down, Theme.Line, i < count - 1)) (moved, delta) = (i, 1);
                if (Theme.IconButton(new Rect(x + 106, y, 44, height), Theme.Symbol.Cross, Theme.Bad)) removed = entry;
            }
            GUI.EndScrollView();
            // Après la boucle : la liste ne change pas pendant qu'on la dessine.
            if (removed != null) _pool.Remove(removed);
            else if (delta != 0) _pool.Move(moved, delta);
        }
    }
}
