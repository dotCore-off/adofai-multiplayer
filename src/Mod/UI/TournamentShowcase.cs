using System;
using System.Collections.Generic;
using System.Linq;
using TournoiDelom.Game;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>
    /// Scène « Showcase » : un grand écran présente une map, puis la joue en autoplay, avec sa progression au-dessus et,
    /// en bas, sa fiche, ses chiffres et sa place dans le mappool.
    /// </summary>
    internal sealed partial class TournamentView
    {
        private const float ShowTitleHeight = 92, ShowBarHeight = 40, ShowCardHeight = 172;

        // Les étiquettes ne sont recalculées que si le pool change : OnGUI passe plusieurs fois par image.
        private List<(PoolMap Map, string Label)> _labels = new List<(PoolMap, string)>();
        private (object Pool, int Version) _labelsVersion;

        private List<(PoolMap Map, string Label)> Labels()
        {
            var version = _mappool.Version;
            if (ReferenceEquals(_labelsVersion.Pool, version.Pool) && _labelsVersion.Version == version.Version) return _labels;
            _labelsVersion = version;
            _labels = _mappool.Ordered.Select((m, i) => (m, _mappool.LabelOf(m) is var label && label.Length > 0 ? label : (i + 1).ToString())).ToList();
            return _labels;
        }

        private void DrawShowcase(bool controls, bool repaint)
        {
            // Comme pour les écrans des joueurs : les réglages recouvrent l'image, mais reçoivent les clics en premier.
            if (controls && !repaint) DrawShowcaseControls();
            float aspect = (float)Screen.width / Screen.height;
            if (ScreensOnly)
            {
                DrawMainScreen(Fit(new Rect(16, 16, Theme.Width - 32, Theme.Height - 32), aspect));
            }
            else
            {
                float cards = Theme.Height - 16 - ShowCardHeight;
                DrawShowcaseTitle(new Rect(16, 12, Theme.Width - 32, ShowTitleHeight));
                float top = 12 + ShowTitleHeight + 10 + ShowBarHeight + 6;
                var screen = Fit(Rect.MinMaxRect(16, top, Theme.Width - 16, cards - 12), aspect);
                DrawShowcaseProgress(new Rect(screen.x, top - ShowBarHeight - 6, screen.width, ShowBarHeight));
                DrawMainScreen(screen);
                DrawShowcaseCards(new Rect(16, cards, Theme.Width - 32, ShowCardHeight), controls);
            }
            if (controls && repaint) DrawShowcaseControls();
        }

        /// <summary>Plus grand rectangle de ces proportions, au milieu de la zone.</summary>
        private static Rect Fit(Rect area, float aspect)
        {
            float width = Mathf.Min(area.width, area.height * aspect), height = width / aspect;
            return new Rect(area.center.x - width / 2, area.center.y - height / 2, width, height);
        }

        private void DrawShowcaseTitle(Rect r)
        {
            if (Streaming) Theme.Glass(r);
            Theme.Label(new Rect(r.x + 20, r.y + 8, r.width - 40, 48), Room.Name, 38, Theme.Text, true, TextAnchor.MiddleCenter);
            Theme.Label(new Rect(r.x + 20, r.y + 56, r.width - 40, 28), "Map showcase", 21, Theme.Muted, false, TextAnchor.MiddleCenter);
        }

        private void DrawShowcaseProgress(Rect r)
        {
            Theme.Glass(r);
            var details = _showcase.Details;
            float speed = _showcase.Settings.Speed;
            double total = details.Seconds, elapsed = _showcase.IsPlaying ? details.Elapsed : 0;
            const float time = 66; // « 12:34 » y tient : la barre ne bouge pas quand les chiffres changent
            Theme.Label(new Rect(r.x + 18, r.y, time, r.height), Theme.Time(elapsed / speed), 21, Theme.Text, true);
            if (total > 0) Theme.Label(new Rect(r.xMax - 18 - time, r.y, time, r.height), Theme.Time(total / speed), 21, Theme.Muted, true, TextAnchor.MiddleRight);
            var bar = new Rect(r.x + 18 + time + 8, r.center.y - 5, r.width - 2 * (18 + time + 8), 10);
            Theme.Pill(bar, Theme.Line);
            if (total <= 0 || elapsed <= 0) return;
            bar.width = Mathf.Max(bar.height, bar.width * (float)(elapsed / total));
            Theme.Pill(bar, Theme.Gold);
        }

        private void DrawMainScreen(Rect r)
        {
            Theme.Halo(r, new Color(0, 0, 0, 0.4f));
            Texture image = null;
            if (_showcase.IsPlaying && Event.current.type == EventType.Repaint)
                image = Stage.MainScreen(Mathf.RoundToInt(r.height * Screen.height / Theme.Height));
            if (image != null)
            {
                GUI.DrawTexture(r, image, ScaleMode.StretchToFill, false);
                return;
            }
            Theme.Fill(r, Theme.Panel);
            string text = ShowcaseText();
            if (_showcase.Details.Image != null && Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(r, _showcase.Details.Image, ScaleMode.ScaleAndCrop, false);
                if (text != null) Theme.Fill(r, new Color(0.03f, 0.04f, 0.08f, 0.55f)); // sinon l'image est montrée telle quelle
            }
            if (text != null) Theme.Label(r, text, 40, Theme.Text, true, TextAnchor.MiddleCenter);
        }

        /// <summary>Ce qui s'affiche à la place de l'image, ou null.</summary>
        private string ShowcaseText()
        {
            if (_session.StartsAt != null || Following || Room.Phase != RoomPhase.Lobby) return Waiting() ?? "Match in progress";
            if (_showcase.Map == null) return "No map to show yet";
            return _showcase.Status;
        }

        // ---- Bandeau du bas ----

        private void DrawShowcaseCards(Rect r, bool interactive)
        {
            var labels = Labels();
            float pool = labels.Count == 0 ? 0 : Mathf.Round(r.width * 0.27f), facts = Mathf.Round(r.width * 0.27f);
            float card = r.width - facts - 12 - (pool > 0 ? pool + 12 : 0);
            DrawShowcaseMap(new Rect(r.x, r.y, card, r.height), labels);
            DrawShowcaseFacts(new Rect(r.x + card + 12, r.y, facts, r.height));
            if (pool > 0) DrawShowcasePool(new Rect(r.xMax - pool, r.y, pool, r.height), labels, interactive);
        }

        private void DrawShowcaseMap(Rect r, List<(PoolMap Map, string Label)> labels)
        {
            Theme.Glass(r);
            var map = _showcase.Map;
            if (map == null)
            {
                Theme.Label(r, "No map to show yet", 28, Theme.Muted, true, TextAnchor.MiddleCenter);
                return;
            }
            Theme.Cover(r, _showcase.Details.Image);
            float x = r.x + 28, w = r.width - 56;
            var place = labels.Find(l => l.Map.Is(map));
            if (place.Map != null)
            {
                float width = Mathf.Max(74, Theme.TextWidth(place.Label, 26, true) + 32);
                var tag = new Rect(r.xMax - 28 - width, r.center.y - 24, width, 48);
                Theme.Round(tag, Theme.OfCategory(place.Map.Category));
                Theme.Label(tag, place.Label, 26, Color.white, true, TextAnchor.MiddleCenter);
                w -= width + 20;
            }
            const float titleHeight = 54, creditHeight = 33;
            var credits = MapLibrary.Credits(map);
            string title = MapLibrary.DisplayTitle(map);
            float top = r.center.y - (titleHeight + credits.Length * creditHeight) / 2;
            Theme.Label(new Rect(x, top, w, titleHeight), title, Theme.SizeToFit(title, w, 40, 28, true), Theme.Text, true);
            for (int i = 0; i < credits.Length; i++)
                Theme.Label(new Rect(x, top + titleHeight + i * creditHeight, w, creditHeight), credits[i], 24, Theme.Text);
        }

        /// <summary>Toujours à la même place : la durée n'est connue qu'une fois la map chargée.</summary>
        private static readonly string[] ShowcaseFacts = { "BPM", "Length", "Tiles", "Difficulty", "Speed", "Judgement" };

        private void DrawShowcaseFacts(Rect r)
        {
            Theme.Glass(r);
            if (_showcase.Map == null) return;
            var rules = _showcase.Settings;
            var known = Facts(_showcase.Details, rules);
            known.Add(("Judgement", Theme.Difficulties[(int)rules.Difficulty]));
            const int columns = 3;
            float width = (r.width - 40) / columns, height = (r.height - 24) / 2;
            for (int i = 0; i < ShowcaseFacts.Length; i++)
            {
                var cell = new Rect(r.x + 20 + i % columns * width, r.y + 12 + i / columns * height, width, height);
                Theme.Label(new Rect(cell.x, cell.center.y - 33, cell.width, 26), ShowcaseFacts[i], 18, Theme.Muted, false, TextAnchor.MiddleCenter);
                Theme.Label(new Rect(cell.x, cell.center.y - 7, cell.width, 40), known.Find(f => f.Name == ShowcaseFacts[i]).Value ?? "–", 28, Theme.Text, true, TextAnchor.MiddleCenter);
            }
        }

        private void DrawShowcasePool(Rect r, List<(PoolMap Map, string Label)> labels, bool interactive)
        {
            const float gap = 8, maxWidth = 92, maxHeight = 44;
            Theme.Glass(r);
            var area = new Rect(r.x + 16, r.y + 14, r.width - 32, r.height - 28);
            // Le nombre de colonnes qui donne les plus grandes étiquettes.
            int columns = 1;
            float best = 0;
            for (int c = 1; c <= labels.Count; c++)
            {
                int rows = (labels.Count + c - 1) / c;
                float w = Mathf.Min(maxWidth, (area.width - (c - 1) * gap) / c), h = Mathf.Min(maxHeight, (area.height - (rows - 1) * gap) / rows);
                float size = Mathf.Min(w / 2, h);
                if (size <= best + 0.5f) continue;
                best = size;
                columns = c;
            }
            int lines = (labels.Count + columns - 1) / columns;
            float width = Mathf.Min(maxWidth, (area.width - (columns - 1) * gap) / columns), height = Mathf.Min(maxHeight, (area.height - (lines - 1) * gap) / lines);
            float x0 = area.center.x - (columns * (width + gap) - gap) / 2, y0 = area.center.y - (lines * (height + gap) - gap) / 2;
            int text = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(height * 0.5f, width * 0.27f)), 11, 22);
            var dark = new Color(0.06f, 0.07f, 0.12f);
            for (int i = 0; i < labels.Count; i++)
            {
                var (map, label) = labels[i];
                var cell = new Rect(x0 + i % columns * (width + gap), y0 + i / columns * (height + gap), width, height);
                bool current = map.Is(_showcase.Map), hover = interactive && cell.Contains(Event.current.mousePosition);
                float alpha = map.State == PoolState.Banned && !current ? 0.35f : 1;
                var color = Theme.OfCategory(map.Category);
                if (color == Theme.Line) color = Theme.Text; // sans catégorie
                Theme.Round(cell, current ? Theme.Gold : hover ? Theme.PanelLight : dark);
                Theme.Outline(cell, current ? Color.white : Theme.Fade(color, 0.6f * alpha));
                Theme.Label(cell, label, text, current ? dark : Theme.Fade(color, alpha), true, TextAnchor.MiddleCenter);
                if (!interactive) continue;
                Theme.Tip(cell, Help.ShowcaseMap);
                if (Theme.Clicked(cell) && _showcase.CanShow) _showcase.Select(map.Map);
            }
        }

        // ---- Commandes ----

        private void DrawShowcaseControls()
        {
            var r = new Rect(16, GridTop, Theme.Width - 32, 64);
            KeepControls(r);
            Theme.Glass(r, 0.92f);
            float x = r.x + 12, y = r.y + 8;
            DrawScenes(x, y);
            x += ScenesWidth + 18;
            bool several = Labels().Count > 1;
            if (Theme.Button(new Rect(x, y, 130, 48), "Previous", Theme.Line, several && _showcase.CanShow, 19)) ShowNeighbour(-1);
            var play = new Rect(x + 140, y, 130, 48);
            Theme.Tip(play, Help.ShowcasePlay);
            if (Theme.Button(play, _showcase.IsActive ? "Stop" : "Play map", _showcase.IsActive ? Theme.Fire : Theme.Good, _showcase.CanPlay, 19)) TogglePlaying();
            if (Theme.Button(new Rect(x + 280, y, 130, 48), "Next", Theme.Line, several && _showcase.CanShow, 19)) ShowNeighbour(1);
            DrawStreamBar(r);
            DrawRoomButton(new Rect(r.xMax - 206, y, 190, 48));
        }

        /// <summary>Présente une map, en passant d'abord à la scène « Showcase » s'il le faut.</summary>
        private void ShowInShowcase(MapInfo map)
        {
            if (!_showcase.CanShow)
            {
                _session.Notify("A map can only be shown between two matches.");
                return;
            }
            if (Hidden) ShowRequested?.Invoke(); // demandé depuis la fenêtre pendant que le jeu montre les réglages
            if (_scene == Scene.Showcase && _wantedScene == Scene.Showcase)
            {
                _showcase.Select(map);
                return;
            }
            _chosen = map;
            if (_scene != Scene.Showcase)
            {
                ShowScene(Scene.Showcase);
                return;
            }
            // Le départ de la scène n'a pas encore eu lieu : il est annulé.
            _wantedScene = Scene.Mappool;
            ShowScene(Scene.Showcase);
        }

        private void TogglePlaying()
        {
            if (_showcase.IsActive) _showcase.Stop();
            else _showcase.Play();
        }

        private void ShowNeighbour(int step)
        {
            var labels = Labels();
            if (labels.Count == 0) return;
            int at = labels.FindIndex(l => l.Map.Is(_showcase.Map));
            // Une map hors du pool n'a pas de voisine : on entre dans le pool par un bout.
            int next = at < 0 ? step > 0 ? 0 : labels.Count - 1 : (at + step + labels.Count) % labels.Count;
            _showcase.Select(labels[next].Map.Map);
        }

        /// <summary>État de la scène pour la fenêtre de stream.</summary>
        private object DescribeShowcase() => new
        {
            map = _showcase.Map == null ? null : MapLibrary.DisplayTitle(_showcase.Map),
            id = Labels().Find(l => l.Map.Is(_showcase.Map)).Map?.Uid,
            status = ShowcaseText() ?? (_showcase.IsOver ? "Finished" : _showcase.IsPlaying ? "Playing" : "Ready to play"),
            active = _showcase.IsActive,
            canPlay = _showcase.CanPlay,
            canShow = _showcase.CanShow
        };
    }
}
