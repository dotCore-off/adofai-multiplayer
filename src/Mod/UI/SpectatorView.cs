using System.Collections.Generic;
using System.Linq;
using TournoiDelom.Game;
using TournoiDelom.Game.Tournament;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>Par-dessus la map du spectateur : statistiques de tous les joueurs et joueur observé. Pas de chat tant que la map est en cours.</summary>
    internal sealed class SpectatorView
    {
        private const float PanelWidth = 520f;

        private readonly Session _session;
        private readonly MatchRunner _match;
        private readonly ScoreView _scores;
        private readonly EmoteView _emotes;
        private readonly MapDetails _details;
        private bool _table;

        public SpectatorView(Session session, MatchRunner match, ScoreView scores, EmoteView emotes, MapDetails details)
        {
            _session = session;
            _match = match;
            _scores = scores;
            _emotes = emotes;
            _details = details;
        }

        public void Draw()
        {
            var room = _session.Room;
            if (room == null) return;
            var spectator = _match.Spectator;
            var order = spectator.Scores.Values.OrderBy(x => x, new ScoreView.LiveOrder(_match.Settings.WinCondition)).ToList();
            HandleKeys(order);

            if (_table)
            {
                Theme.Fill(new Rect(0, 0, Theme.Width, Theme.Height), Theme.Backdrop);
                float width = Mathf.Min(1640f, Theme.Width - 80f);
                var area = new Rect((Theme.Width - width) / 2, 50, width, Theme.Height - 100);
                _scores.DrawLive(new Rect(area.x, area.y, area.width, area.height - 70), spectator.Scores, chat: false);
                if (Theme.Button(new Rect(area.center.x - 180, area.yMax - 56, 360, 56), "Back to the map  (Tab)", Theme.Ice, true, 22)) _table = false;
                return;
            }

            DrawTags(spectator);
            if (spectator.Observed != null) _emotes.Draw(new Rect(0, 0, Theme.Width, Theme.Height), spectator.ObservedId);
            DrawPlayers(order);
            DrawButtons();
            DrawObserved(spectator.Observed);
        }

        private void HandleKeys(List<LiveScore> order)
        {
            var e = Event.current;
            if (e.type != EventType.KeyDown || GUIUtility.keyboardControl != 0) return;
            switch (e.keyCode)
            {
                case KeyCode.Tab: _table = !_table; break;
                case KeyCode.UpArrow:
                case KeyCode.LeftArrow: Step(order, -1); break;
                case KeyCode.DownArrow:
                case KeyCode.RightArrow: Step(order, 1); break;
                default: return;
            }
            e.Use();
        }

        private void Step(List<LiveScore> order, int delta)
        {
            if (order.Count == 0) return;
            int i = order.FindIndex(x => x.Player.PlayerId == _match.Spectator.ObservedId);
            _match.Spectator.Observe(order[(i + delta + order.Count) % order.Count].Player.PlayerId);
        }

        // ---- Tous les joueurs ----

        private void DrawPlayers(List<LiveScore> order)
        {
            var s = _match.Settings;
            const float top = 108; // titre, règles et progression
            float rowHeight = Mathf.Clamp((Theme.Height - 194) / Mathf.Max(1, order.Count), 50, 72);
            var panel = new Rect(24, 24, PanelWidth, top + 10 + order.Count * rowHeight);
            Theme.Glass(panel, 0.8f);
            Theme.Label(new Rect(panel.x + 20, panel.y + 10, panel.width - 40, 34), MapLibrary.DisplayTitle(_session.Room.Map), 24, Theme.Text, true);
            Theme.Label(new Rect(panel.x + 20, panel.y + 42, panel.width - 40, 26),
                Theme.WinConditions[(int)s.WinCondition] + "  ·  " + Theme.Speed(s.Speed) + "  ·  " + (s.NoFail ? "No-fail" : "Elimination"), 18, Theme.Muted);
            DrawProgress(new Rect(panel.x + 20, panel.y + 74, panel.width - 40, 22), s.Speed);

            for (int i = 0; i < order.Count; i++)
            {
                var row = new Rect(panel.x + 10, panel.y + top + i * rowHeight, panel.width - 20, rowHeight - 6);
                DrawPlayer(row, i + 1, order[i], s);
                if (Theme.Clicked(row)) _match.Spectator.Observe(order[i].Player.PlayerId);
                Theme.Tip(row, "Click to follow this player.");
            }
        }

        /// <summary>Temps écoulé, barre et durée de la map, à la vitesse de la partie.</summary>
        private void DrawProgress(Rect r, float speed)
        {
            double total = _details.Seconds, elapsed = _match.Phase == LocalPhase.Playing ? _details.Elapsed : 0;
            const float time = 52; // « 12:34 » y tient : la barre ne bouge pas quand les chiffres changent
            Theme.Label(new Rect(r.x, r.y, time, r.height), Theme.Time(elapsed / speed), 18, Theme.Text, true);
            if (total > 0) Theme.Label(new Rect(r.xMax - time, r.y, time, r.height), Theme.Time(total / speed), 18, Theme.Muted, true, TextAnchor.MiddleRight);
            var bar = new Rect(r.x + time + 6, r.center.y - 4, r.width - 2 * (time + 6), 8);
            Theme.Pill(bar, Theme.Line);
            if (total <= 0 || elapsed <= 0) return;
            bar.width = Mathf.Max(bar.height, bar.width * (float)(elapsed / total));
            Theme.Pill(bar, Theme.Ice);
        }

        private void DrawPlayer(Rect row, int rank, LiveScore live, RoomSettings s)
        {
            var p = live.Player;
            var score = p.Score;
            bool observed = p.PlayerId == _match.Spectator.ObservedId;
            bool playing = p.Status == PlayStatus.Playing;
            Theme.Round(row, row.Contains(Event.current.mousePosition) ? Theme.Hover : Theme.Well);

            if (observed)
            {
                Theme.Outline(row, Theme.Ice);
            }

            float half = (row.height - 6) / 2;
            Theme.Label(new Rect(row.x + 10, row.y, 36, row.height - 6), rank.ToString(), 22, rank == 1 ? Theme.Gold : Theme.Muted, true, TextAnchor.MiddleCenter);
            Theme.Label(new Rect(row.x + 54, row.y + 1, 210, half), p.Name, 21, Theme.Text, true);

            string main = s.WinCondition == WinCondition.MaxCombo ? score.MaxCombo + " max"
                : Theme.Percent(s.WinCondition == WinCondition.Accuracy ? score.Accuracy : score.XAccuracy);
            Theme.Label(new Rect(row.xMax - 202, row.y + 1, 190, half), main, 21, Theme.Gold, true, TextAnchor.MiddleRight);

            string details = "Acc " + Theme.Percent(score.Accuracy) + "   X " + Theme.Percent(score.XAccuracy);
            if (s.NoFail) details += "   " + score.Combo + "x";
            Theme.Label(new Rect(row.x + 54, row.y + half, 260, half), details, 16, Theme.Muted);

            var right = new Rect(row.xMax - 202, row.y + half, 190, half);
            var (status, color) = ScoreView.Describe(p.Status);
            if (!playing) Theme.Label(right, status, 16, color, true, TextAnchor.MiddleRight);
            else if (live.Recent.Count > 0)
            {
                var hit = live.Recent[live.Recent.Count - 1];
                string text = Theme.NameOf(hit.J);
                if (hit.J != Judgement.Miss && hit.J != Judgement.Overload) text += "  " + Theme.Ms(hit.Ms);
                Theme.Label(right, text, 16, Theme.Of(hit.J), true, TextAnchor.MiddleRight);
            }
            Theme.Bar(new Rect(row.x + 10, row.yMax - 5, row.width - 20, 3), score.Progress, color);
        }

        // ---- Joueur observé ----

        private void DrawObserved(LiveScore live)
        {
            if (live == null) return;
            var p = live.Player;
            var r = new Rect(Theme.Width / 2 - 330, Theme.Height - 154, 660, 130);
            Theme.Glass(r, 0.8f);
            float bar = EmoteView.BarWidth(r.width);
            _emotes.DrawBar(new Rect(r.center.x - bar / 2, r.y - 56, bar, 46), p.PlayerId, keys: true);

            if (Theme.IconButton(new Rect(r.x + 12, r.y + 14, 40, 46), Theme.Symbol.Left, Theme.Line)) StepInOrder(-1);
            if (Theme.IconButton(new Rect(r.xMax - 52, r.y + 14, 40, 46), Theme.Symbol.Right, Theme.Line)) StepInOrder(1);

            bool over = p.Status == PlayStatus.Failed || p.Status == PlayStatus.Forfeit;
            string title = p.Name;
            if (over) title += "  ·  Out at " + Mathf.FloorToInt(p.Score.Progress * 100) + "%";
            Theme.Label(new Rect(r.x + 64, r.y + 10, 250, 54), title, 26, over ? Theme.Bad : Theme.Ice, true);
            string stats = Theme.Percent(p.Score.Accuracy) + "  ·  X " + Theme.Percent(p.Score.XAccuracy);
            if (_match.Settings.NoFail) stats += "  ·  " + p.Score.Combo + "x";
            Theme.Label(new Rect(r.x + 318, r.y + 10, r.width - 382, 54), stats, 19, Theme.Text, true, TextAnchor.MiddleRight);
            ScoreView.DrawHits(new Rect(r.x + 18, r.y + 66, r.width - 36, 54), live.Recent);
        }

        private void StepInOrder(int delta) =>
            Step(_match.Spectator.Scores.Values.OrderBy(x => x, new ScoreView.LiveOrder(_match.Settings.WinCondition)).ToList(), delta);

        private void DrawButtons()
        {
            float x = Theme.Width - 24;
            if (_session.IsHost && Theme.Button(new Rect(x -= 180, 24, 180, 48), "Stop match", Theme.Bad, true, 19)) _session.Send(new StopMatch());
            if (Theme.Button(new Rect(x -= 232, 24, 220, 48), "Full scores  (Tab)", Theme.Line, true, 19)) _table = true;
        }

        // ---- Repères sur la map ----

        private void DrawTags(Spectator spectator)
        {
            if (_match.Phase != LocalPhase.Playing || ADOBase.controller == null || scrCamera.instance == null) return;
            var camera = scrCamera.instance.camobj;

            foreach (var live in spectator.Scores.Values)
            {
                var floor = spectator.FloorOfElimination(live.Player.PlayerId);
                if (floor != null) Tag(camera, floor.transform.position, "X  " + live.Player.Name, Theme.Bad, 30);
            }
            var planet = ADOBase.controller.playerOne?.planetarySystem?.chosenPlanet;
            var observed = spectator.Observed;
            if (planet != null && observed != null && observed.Player.Status == PlayStatus.Playing)
                Tag(camera, planet.transform.position, observed.Player.Name, Theme.Ice, 64);
        }

        private static void Tag(Camera camera, Vector3 world, string text, Color color, float below)
        {
            var v = camera.WorldToViewportPoint(world);
            if (v.z < 0 || v.x < 0 || v.x > 1 || v.y < 0 || v.y > 1) return;
            float w = Theme.TextWidth(text, 18, true) + 24;
            var r = new Rect(v.x * Theme.Width - w / 2, (1 - v.y) * Theme.Height + below, w, 30);
            Theme.Round(r, Theme.Fade(Theme.Panel, 0.8f));
            Theme.Label(r, text, 18, color, true, TextAnchor.MiddleCenter);
        }
    }
}
