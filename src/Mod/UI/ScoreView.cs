using System;
using System.Collections.Generic;
using System.Linq;
using TournoiDelom.Game;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>Suivi en direct (spectateur, ou joueur ayant déjà terminé) et écran de fin.</summary>
    internal sealed class ScoreView
    {
        private const float MaxErrorMs = 100f;
        private const float ChatHeight = 230f;

        private readonly Session _session;
        private readonly MatchRunner _match;
        private readonly Action _close;
        private readonly ChatView _chat;
        private Vector2 _scroll;

        public ScoreView(Session session, MatchRunner match, ChatView chat, Action close)
        {
            _chat = chat;
            _session = session;
            _match = match;
            _close = close;
        }

        private readonly struct Column
        {
            public readonly string Title;
            public readonly float Width;
            public readonly bool Highlight;
            public Column(string title, float width, bool highlight = false)
            {
                Title = title;
                Width = width;
                Highlight = highlight;
            }
        }

        /// <summary>Calcule les cellules d'une ligne : la largeur restante va à la colonne de largeur 0.</summary>
        private static Rect[] Cells(Rect row, IReadOnlyList<Column> columns)
        {
            float free = row.width - columns.Sum(c => c.Width);
            var cells = new Rect[columns.Count];
            float x = row.x;
            for (int i = 0; i < cells.Length; i++)
            {
                float w = columns[i].Width > 0 ? columns[i].Width : free;
                cells[i] = new Rect(x + 8, row.y, w - 16, row.height);
                x += w;
            }
            return cells;
        }

        private static void DrawHeader(Rect row, IReadOnlyList<Column> columns)
        {
            var cells = Cells(row, columns);
            for (int i = 0; i < cells.Length; i++)
                Theme.Label(cells[i], columns[i].Title, 19, columns[i].Highlight ? Theme.Gold : Theme.Muted, columns[i].Highlight,
                    i == 1 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
        }

        // ---- En direct ----

        /// <param name="chat">Faux quand la vue du spectateur affiche déjà le chat ailleurs.</param>
        public void DrawLive(Rect area, Dictionary<int, LiveScore> players, bool chat)
        {
            if (chat)
            {
                _chat.Draw(new Rect(area.x, area.yMax - ChatHeight, area.width, ChatHeight));
                area.height -= ChatHeight + 20;
            }
            var room = _session.Room;
            var s = room.Settings;
            bool loading = room.Phase == RoomPhase.Loading;

            Theme.Label(new Rect(area.x, area.y, area.width - 320, 52), MapLibrary.DisplayTitle(room.Map), 38, Theme.Text, true);
            string info = loading ? "Players are loading the map…"
                : _match.Phase == LocalPhase.Done ? "You are done. Waiting for the other players."
                : "Match in progress";
            info += $"  ·  Victory: {Theme.WinConditions[(int)s.WinCondition]}  ·  {Theme.Speed(s.Speed)}  ·  {(s.NoFail ? "No-fail" : "Elimination")}";
            Theme.Label(new Rect(area.x, area.y + 54, area.width - 320, 32), info, 21, Theme.Muted);
            if (_session.IsHost && Theme.Button(new Rect(area.xMax - 280, area.y + 8, 280, 52), "Stop match", Theme.Bad, true, 20))
                _session.Send(new StopMatch());

            var columns = new List<Column>
            {
                new Column("#", 60), new Column("Player", 0), new Column("Progress", 190),
                new Column("Accuracy", 150, s.WinCondition == WinCondition.Accuracy),
                new Column("X-Accuracy", 150, s.WinCondition == WinCondition.XAccuracy)
            };
            if (s.NoFail) columns.Add(new Column("Combo (max)", 170, s.WinCondition == WinCondition.MaxCombo));
            columns.Add(new Column("Last hit", 200));
            columns.Add(new Column("Hit timing", 400));

            var table = new Rect(area.x, area.y + 110, area.width, area.height - 110);
            Theme.Glass(table);
            var rowsArea = new Rect(table.x + 16, table.y + 60, table.width - 32, table.height - 76);
            DrawHeader(new Rect(rowsArea.x, table.y + 14, rowsArea.width - 20, 40), columns);

            var scores = players.Values.OrderBy(x => x, new LiveOrder(s.WinCondition)).ToList();
            float rowHeight = Mathf.Clamp(rowsArea.height / Mathf.Max(1, scores.Count), 60, 92);
            _scroll = GUI.BeginScrollView(rowsArea, _scroll, new Rect(0, 0, rowsArea.width - 20, scores.Count * rowHeight));
            for (int i = 0; i < scores.Count; i++)
                DrawLiveRow(new Rect(0, i * rowHeight, rowsArea.width - 20, rowHeight - 8), i + 1, scores[i], s, columns);
            GUI.EndScrollView();
        }

        private void DrawLiveRow(Rect row, int rank, LiveScore live, RoomSettings s, IReadOnlyList<Column> columns)
        {
            var p = live.Player;
            var score = p.Score;
            bool outOfGame = p.Status == PlayStatus.Failed || p.Status == PlayStatus.Forfeit;
            Theme.Round(row, Theme.Well);
            var old = GUI.color;
            if (outOfGame) GUI.color = new Color(1, 1, 1, 0.5f);

            var c = Cells(row, columns);
            int i = 0;
            Theme.Label(c[i++], rank.ToString(), 26, rank == 1 && !outOfGame ? Theme.Gold : Theme.Muted, true, TextAnchor.MiddleCenter);
            Theme.Label(c[i++], p.Name, 26, p.PlayerId == _session.PlayerId ? Theme.Ice : Theme.Text, true);

            var progress = c[i++];
            var (status, color) = Describe(p.Status);
            string text = p.Status == PlayStatus.Playing ? Mathf.FloorToInt(score.Progress * 100) + "%" : status;
            Theme.Label(new Rect(progress.x, progress.y, progress.width, progress.height - 14), text, 21, color, true, TextAnchor.MiddleCenter);
            Theme.Bar(new Rect(progress.x, progress.yMax - 16, progress.width, 6), score.Progress, color);

            Metric(c[i++], Theme.Percent(score.Accuracy), s.WinCondition == WinCondition.Accuracy);
            Metric(c[i++], Theme.Percent(score.XAccuracy), s.WinCondition == WinCondition.XAccuracy);
            if (s.NoFail) Metric(c[i++], score.Combo + "  (" + score.MaxCombo + ")", s.WinCondition == WinCondition.MaxCombo);

            var last = c[i++];
            if (live.Recent.Count > 0)
            {
                var hit = live.Recent[live.Recent.Count - 1];
                Theme.Label(new Rect(last.x, last.y + last.height * 0.08f, last.width, last.height * 0.46f), Theme.NameOf(hit.J), 22, Theme.Of(hit.J), true, TextAnchor.MiddleCenter);
                if (hit.J != Judgement.Miss && hit.J != Judgement.Overload)
                    Theme.Label(new Rect(last.x, last.y + last.height * 0.48f, last.width, last.height * 0.42f), Theme.Ms(hit.Ms), 19, Theme.Muted, false, TextAnchor.MiddleCenter);
            }
            DrawHits(c[i], live.Recent);
            GUI.color = old;
        }

        /// <summary>Une barre par frappe, la plus récente à droite : au-dessus de la ligne = en avance, en dessous = en retard.</summary>
        internal static void DrawHits(Rect r, List<HitInfo> hits)
        {
            float middle = r.center.y, half = r.height / 2 - 6, slot = r.width / LiveScore.MaxRecentHits;
            Theme.Fill(new Rect(r.x, middle - 0.5f, r.width, 1), Theme.Line);
            for (int i = 0; i < hits.Count; i++)
            {
                var hit = hits[hits.Count - 1 - i];
                float x = r.xMax - (i + 1) * slot;
                var color = Theme.Of(hit.J);
                if (hit.J == Judgement.Miss || hit.J == Judgement.Overload)
                {
                    Theme.Fill(new Rect(x, middle - half, slot - 2, half * 2), color);
                    continue;
                }
                float length = Mathf.Max(3f, Mathf.Clamp01(Mathf.Abs(hit.Ms) / MaxErrorMs) * half);
                Theme.Fill(new Rect(x, hit.Ms < 0 ? middle - length : middle, slot - 2, length), color);
            }
        }

        private static void Metric(Rect r, string text, bool highlight) =>
            Theme.Label(r, text, 24, highlight ? Theme.Gold : Theme.Text, highlight, TextAnchor.MiddleCenter);

        internal static (string, Color) Describe(PlayStatus status)
        {
            switch (status)
            {
                case PlayStatus.Loading: return ("Loading", Theme.Muted);
                case PlayStatus.Loaded: return ("Loaded", Theme.Good);
                case PlayStatus.Playing: return ("Playing", Theme.Ice);
                case PlayStatus.Finished: return ("Finished", Theme.Good);
                case PlayStatus.Failed: return ("Eliminated", Theme.Bad);
                default: return ("Forfeit", Theme.Bad);
            }
        }

        /// <summary>Ordre provisoire pendant la partie. Le classement final est calculé par le serveur.</summary>
        internal sealed class LiveOrder : IComparer<LiveScore>
        {
            private readonly WinCondition _condition;
            public LiveOrder(WinCondition condition) { _condition = condition; }

            private double Value(PlayerScore p)
            {
                if (p.Status == PlayStatus.Forfeit) return -1000;
                switch (_condition)
                {
                    case WinCondition.MaxCombo: return p.Score.MaxCombo;
                    case WinCondition.Accuracy: return p.Score.Accuracy - (p.Status == PlayStatus.Failed ? 100 : 0);
                    default: return p.Score.XAccuracy - (p.Status == PlayStatus.Failed ? 100 : 0);
                }
            }

            public int Compare(LiveScore a, LiveScore b)
            {
                int c = Value(b.Player).CompareTo(Value(a.Player));
                return c != 0 ? c : a.Player.PlayerId.CompareTo(b.Player.PlayerId);
            }
        }

        // ---- Écran de fin ----

        /// <summary>L'équipe qui gagne la map ou la rencontre, ou la raison pour laquelle personne ne marque.</summary>
        internal static string TeamResult(MatchResults results, RoomInfo room)
        {
            string wins = results.IsFinal ? " wins the match!" : " wins this map";
            if (results.Winner == Team.Red) return (room?.Red.Name ?? "Red") + wins;
            if (results.Winner == Team.Blue) return (room?.Blue.Name ?? "Blue") + wins;
            return results.Stopped ? "Match stopped: no point" : results.RedScore == results.BlueScore ? "Tie: no point" : "No opponent: no point";
        }

        public void DrawResults(Rect area)
        {
            var results = _session.Results;
            var s = results.Settings;
            var winners = results.Ranking.Where(r => r.IsWinner).Select(r => r.Name).ToList();
            string title = s.Teams ? TeamResult(results, _session.Room) : winners.Count == 0 ? "No winner" : winners.Count == 1 ? winners[0] + " wins!" : "Tie: " + string.Join(", ", winners);

            if (winners.Count > 0) Theme.Glow(new Vector2(area.center.x, area.y + 50), 520, Theme.Fade(s.Teams ? Theme.Of(results.Winner) : Theme.Gold, 0.3f));
            Theme.Label(new Rect(area.x, area.y, area.width, 80), title, 56, winners.Count == 0 ? Theme.Muted : s.Teams ? Theme.Of(results.Winner) : Theme.Gold, true, TextAnchor.MiddleCenter);
            Theme.Label(new Rect(area.x, area.y + 84, area.width, 34),
                MapLibrary.DisplayTitle(results.Map) + "  ·  Victory: " + Theme.WinConditions[(int)s.WinCondition] + "  ·  " + Theme.Speed(s.Speed),
                23, Theme.Muted, false, TextAnchor.MiddleCenter);

            var columns = new[]
            {
                new Column("#", 70), new Column("Player", 0), new Column("Status", 190),
                new Column("Accuracy", 160, s.WinCondition == WinCondition.Accuracy),
                new Column("X-Accuracy", 160, s.WinCondition == WinCondition.XAccuracy),
                new Column("Max combo", 150, s.WinCondition == WinCondition.MaxCombo),
                new Column("Hits", 520)
            };
            var table = new Rect(area.x, area.y + 146, area.width, area.height - 256 - ChatHeight - 20);
            _chat.Draw(new Rect(area.x, table.yMax + 20, area.width, ChatHeight));
            Theme.Glass(table);
            var rowsArea = new Rect(table.x + 16, table.y + 60, table.width - 32, table.height - 76);
            DrawHeader(new Rect(rowsArea.x, table.y + 14, rowsArea.width - 20, 40), columns);

            const float rowHeight = 80;
            _scroll = GUI.BeginScrollView(rowsArea, _scroll, new Rect(0, 0, rowsArea.width - 20, results.Ranking.Count * rowHeight));
            for (int n = 0; n < results.Ranking.Count; n++)
            {
                var r = results.Ranking[n];
                var row = new Rect(0, n * rowHeight, rowsArea.width - 20, rowHeight - 8);
                Theme.Round(row, r.IsWinner ? Theme.Fade(Theme.Gold, 0.14f) : Theme.Well);
                if (r.IsWinner) Theme.Outline(row, Theme.Gold);

                var c = Cells(row, columns);
                var (status, color) = Describe(r.Status);
                if (r.Status == PlayStatus.Failed) status = "Out at " + Mathf.FloorToInt(r.Score.Progress * 100) + "%";
                Theme.Label(c[0], r.Rank.ToString(), 30, r.IsWinner ? Theme.Gold : Theme.Muted, true, TextAnchor.MiddleCenter);
                var fun = FunTitle.Of(results, r.PlayerId);
                Theme.Label(new Rect(c[1].x, c[1].y + 6, c[1].width, 36), r.Name, 28, s.Teams ? Theme.Of(r.Team) : r.PlayerId == _session.PlayerId ? Theme.Ice : Theme.Text, true);
                Theme.Label(new Rect(c[1].x, c[1].y + 41, c[1].width, 25), fun.Text, 18, Theme.Gold);
                if (fun.Reason.Length > 0) Theme.Tip(c[1], fun.Reason);
                Theme.Label(c[2], status, 21, color, true, TextAnchor.MiddleCenter);
                Metric(c[3], Theme.Percent(r.Score.Accuracy), columns[3].Highlight);
                Metric(c[4], Theme.Percent(r.Score.XAccuracy), columns[4].Highlight);
                Metric(c[5], r.Score.MaxCombo.ToString(), columns[5].Highlight);
                DrawCounts(c[6], r.Score.Counts);
            }
            GUI.EndScrollView();

            if (!Theme.Button(new Rect(area.center.x - 200, area.yMax - 80, 400, 70), "Back to room", Theme.Fire, true, 28)) return;
            _session.DismissResults();
            _match.Leave();
            if (_session.Room == null) _close();
        }

        private static readonly (string Title, Judgement[] Of)[] CountGroups =
        {
            ("X", new[] { Judgement.XPerfect }),
            ("Perfect", new[] { Judgement.PerfectMinus, Judgement.PerfectPlus }),
            ("E/L Perf.", new[] { Judgement.EarlyPerfect, Judgement.LatePerfect }),
            ("E/L", new[] { Judgement.VeryEarly, Judgement.VeryLate }),
            ("Too E/L", new[] { Judgement.TooEarly, Judgement.TooLate }),
            ("Misses", new[] { Judgement.Miss, Judgement.Overload })
        };

        private static void DrawCounts(Rect r, int[] counts)
        {
            float w = r.width / CountGroups.Length;
            for (int i = 0; i < CountGroups.Length; i++)
            {
                var (title, judgements) = CountGroups[i];
                int total = judgements.Sum(j => (int)j < counts.Length ? counts[(int)j] : 0);
                var cell = new Rect(r.x + i * w, r.y, w, r.height);
                Theme.Label(new Rect(cell.x, cell.y + 8, w, 32), total.ToString(), 24, total == 0 ? Theme.Muted : Theme.Of(judgements[0]), true, TextAnchor.MiddleCenter);
                Theme.Label(new Rect(cell.x + 2, cell.y + 40, w - 4, 22), title, 14, Theme.Muted, false, TextAnchor.MiddleCenter);
            }
        }
    }
}
