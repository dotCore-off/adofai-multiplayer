using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TournoiDelom.Game;
using TournoiDelom.Game.Tournament;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>
    /// Full-screen view made for streaming: teams and points at the top, one screen per player in the middle, map and chat at the bottom (or the
    /// ranking during a map). Two other scenes show the mappool, and a map played in autoplay. The view stays between maps, and its controls only
    /// appear when the mouse moves.
    /// </summary>
    internal sealed partial class TournamentView
    {
        public enum Scene { Match, Mappool, Showcase }

        private const float GridTop = 156, GridHeight = 540, StripTop = 708, StripHeight = 84, BottomTop = 806, Gap = 8;
        private const float ControlsSeconds = 2.5f;
        private const float WideSeconds = 0.6f;

        private readonly Session _session;
        private readonly MatchRunner _match;
        private readonly ChatView _chat;
        private readonly MapDetails _details;
        private readonly Backdrop _backdrop;
        private readonly MappoolView _mappool;
        private readonly EmoteView _emotes;
        private readonly Celebration _celebration;
        private readonly SceneFade _fade = new SceneFade();
        private readonly Showcase _showcase;
        private Scene _scene;
        /// <summary>Requested scene, during the last frame of the old one.</summary>
        private Scene _wantedScene;
        /// <summary>Map to show as soon as the "Showcase" scene appears.</summary>
        private MapInfo _chosen;
        /// <summary>Width of the map panel in stream mode: 0 next to the chat, 1 over the whole screen during a match.</summary>
        private float _wide;

        // Computed once per frame: OnGUI runs several times, and every allocation brings a garbage collector pause closer.
        private List<Entry> _all, _left, _right;
        private int _entriesFrame = -1;

        private (int Red, int Blue) _points;
        private Vector3 _mouse;
        private float _controlsUntil;

        /// <summary>The host is looking at the room instead of the view.</summary>
        public bool Hidden { get; set; }
        public bool ShowsControls => (_scene == Scene.Mappool && _mappool.Editing) || (!ControlledFromPanel && Time.realtimeSinceStartup < _controlsUntil);

        public TournamentView(Session session, MatchRunner match, MapLibrary maps, WorkshopBrowser workshop, MapRoulette roulette, ChatView chat, MapDetails details, Backdrop backdrop, EmoteView emotes, Celebration celebration)
        {
            _celebration = celebration;
            _session = session;
            _match = match;
            _chat = chat;
            _details = details;
            _backdrop = backdrop;
            _emotes = emotes;
            _mappool = new MappoolView(session, maps, workshop, roulette, () => match.UsesTournamentView);
            _mappool.ShowRequested += ShowInShowcase;
            _showcase = new Showcase(session, match, _mappool.SpeedOf);
            session.RouletteStarted += _ => _showcase.Stop(); // the draw comes first
        }

        public void Dispose()
        {
            _mappool.Dispose();
            _panel?.Dispose();
            _fade.Dispose();
        }

        public void SaveMappool() => _mappool.Save();

        /// <summary>Scene of the player screens. Also called when a map starts.</summary>
        public void ShowMatch()
        {
            GUIUtility.keyboardControl = 0; // the field being typed in is no longer shown
            ShowScene(Scene.Match);
        }

        public void ShowScene(Scene scene)
        {
            if (scene == _wantedScene) return;
            _wantedScene = scene;
            if (scene == Scene.Mappool) _mappool.Opened();
            _fade.Start(() =>
            {
                _scene = scene;
                if (scene != Scene.Mappool)
                {
                    _mappool.Close();
                    GUIUtility.keyboardControl = 0;
                }
                if (scene != Scene.Showcase) _showcase.Stop();
                else if (Room != null) _showcase.Open(_mappool.Ordered.FirstOrDefault()?.Map, _chosen);
                _chosen = null;
            });
        }

        private void ToggleMappool() => ShowScene(_wantedScene == Scene.Mappool ? Scene.Match : Scene.Mappool);

        /// <summary>To call every frame while a room is open, even when the view is hidden: a showcased map stops with it.</summary>
        public void UpdateShowcase(bool shown) => _showcase.Update(shown && _scene == Scene.Showcase);

        public void EndOfFrame() => _fade.EndOfFrame();

        public bool IsShowcase => _scene == Scene.Showcase;
        /// <summary>Map whose preview goes with the current scene, and its speed.</summary>
        public (MapDetails Details, float Speed) MapMusic => IsShowcase ? (_showcase.Details, _showcase.Settings.Speed) : (_details, Room.Settings.Speed);

        private Stage Stage => _match.Stage;
        private RoomInfo Room => _session.Room;
        /// <summary>A match is on screen, and not just a map showcased in autoplay.</summary>
        private bool Following => _match.IsSpectating && !_match.IsShowcasing;
        private RoomSettings Rules => Following ? _match.Settings : Results?.Settings ?? Room.Settings;

        /// <summary>Results to show: never before the end of the replay, nor once the next map is chosen.</summary>
        private MatchResults Results
        {
            get
            {
                var results = _session.Results;
                return results != null && !Following && results.Map?.Key == Room.Map?.Key ? results : null;
            }
        }

        /// <summary>Scores in step with the picture, or live if the level isn't shown.</summary>
        private Dictionary<int, LiveScore> Scores => Following ? _match.Spectator.Scores : _session.Scores;

        public void Update()
        {
            _entriesFrame = -1; // Unity sends clicks before Update: the list they prepared may already be outdated
            if (Input.mousePosition != _mouse || GUIUtility.keyboardControl != 0)
            {
                _mouse = Input.mousePosition;
                _controlsUntil = Time.realtimeSinceStartup + ControlsSeconds;
            }
            _mappool.Update();
            _wide = Mathf.MoveTowards(_wide, Streaming && InGame ? 1 : 0, Time.unscaledDeltaTime / WideSeconds);
            // The point is given as soon as the players finish: showing it during the replay would spoil the end. A reset to zero only announces a
            // new match.
            if (!Following || (Room.Red.Points == 0 && Room.Blue.Points == 0)) _points = (Room.Red.Points, Room.Blue.Points);
        }

        // ---- Players ----

        private sealed class Entry
        {
            public int Id;
            public string Name;
            public Team Team;
            /// <summary>In the room, before the match.</summary>
            public MemberInfo Member;
            /// <summary>During or after the match.</summary>
            public PlayerScore Score;
            public List<HitInfo> Recent;
            public ReplaySlot Slot;
        }

        private List<Entry> Entries()
        {
            IEnumerable<Entry> all;
            if (Results is MatchResults results)
                all = results.Ranking.Select(r => new Entry
                {
                    Id = r.PlayerId, Name = r.Name, Team = r.Team,
                    Score = new PlayerScore { PlayerId = r.PlayerId, Name = r.Name, Team = r.Team, Status = r.Status, Score = r.Score }
                });
            else if (Following || Room.Phase != RoomPhase.Lobby)
                all = Scores.Values.Select(s => new Entry { Id = s.Player.PlayerId, Name = s.Player.Name, Team = s.Player.Team, Score = s.Player, Recent = s.Recent });
            else
                all = Room.Members.Where(m => !m.IsSpectator).Select(m => new Entry { Id = m.Id, Name = m.Name, Team = m.Team, Member = m });
            return all.OrderBy(e => e.Id).ToList();
        }

        private static List<Entry> Side(List<Entry> all, bool left, bool teams)
        {
            if (teams) return all.Where(e => e.Team == (left ? Team.Red : Team.Blue)).ToList();
            int half = Stage.LeftCount(all.Count);
            return left ? all.Take(half).ToList() : all.Skip(half).ToList();
        }

        private static int ScreensPerSide(List<Entry> left, List<Entry> right) =>
            Main.Settings.TournamentScreens > 0 ? Mathf.Min(Main.Settings.TournamentScreens, Stage.MaxPerSide)
                : Mathf.Clamp(Mathf.Max(left.Count, right.Count), 1, Stage.MaxPerSide);

        // ---- Drawing ----

        public void Draw()
        {
            HandleKeys();
            DrawScene();
            _fade.Draw(Streaming ? Theme.OpaqueAreas : null);
        }

        private void DrawScene()
        {
            float middle = Theme.Width / 2;
            bool teams = Rules.Teams, controls = ShowsControls, repaint = Event.current.type == EventType.Repaint;
            var picture = _scene == Scene.Showcase ? _showcase.Details.Image : _details.Image;
            if (Streaming)
            {
                Theme.Fill(new Rect(0, 0, Theme.Width, Theme.Height), Theme.Chroma);
                Theme.Behind = _backdrop.ForPanels(picture);
                if (repaint) Theme.OpaqueAreas.Clear();
            }
            else _backdrop.DrawPicture(picture, Theme.Fire, Theme.Ice);
            if (_scene == Scene.Showcase)
            {
                DrawShowcase(controls, repaint);
                return;
            }
            if (!ScreensOnly || _scene == Scene.Mappool)
            {
                if (!Streaming) DrawHeader(teams);
                else if (teams) DrawScoreboard();
            }
            if (_scene == Scene.Mappool)
            {
                DrawMappool(controls);
                return;
            }

            if (_entriesFrame != Time.frameCount)
            {
                _entriesFrame = Time.frameCount;
                _all = Entries();
                _left = Side(_all, true, teams);
                _right = Side(_all, false, teams);
            }
            List<Entry> all = _all, left = _left, right = _right;
            int screens = ScreensPerSide(left, right);

            // The controls cover the top of the screens: drawn after them, but served first for clicks.
            if (controls && !repaint) DrawControls(screens);
            DrawSide(Grid(left: true), left, true, screens);
            DrawSide(Grid(left: false), right, false, screens);
            if (!ScreensOnly)
            {
                DrawStrip(new Rect(16, StripTop, Theme.Width - 32, StripHeight), all, teams);
                float bottom = Theme.Height - BottomTop - 16;
                var corner = new Rect(16, BottomTop, middle - 24, bottom);
                // In stream mode, the map panel takes the place of the chat: the scores are already on the screens.
                if (InGame && !Streaming) DrawRanking(corner, all, teams);
                else if (!InGame && _wide <= 0) _chat.Draw(corner, stamped: true, canWrite: false);
                DrawMap(Rect.MinMaxRect(Mathf.Lerp(middle + 8, 16, Mathf.SmoothStep(0, 1, _wide)), BottomTop, Theme.Width - 16, BottomTop + bottom));
            }
            if (Results is MatchResults results) Celebrate(results, middle);
            if (controls && repaint) DrawControls(screens);
        }

        /// <summary>Bottom of the header. In stream mode, there is none without teams.</summary>
        private float Top => Streaming && !Rules.Teams ? 16 : GridTop;

        /// <summary>Area of the screens of one side: the full height when nothing else is shown.</summary>
        private Rect Grid(bool left)
        {
            float middle = Theme.Width / 2, top = ScreensOnly ? 16 : Top;
            return new Rect(left ? 16 : middle + 8, top, middle - 24, ScreensOnly ? Theme.Height - 32 : GridTop + GridHeight - top);
        }

        /// <summary>Between two teams, at the end of the match: confetti on one side, tomatoes on the other. Otherwise, confetti after every map.</summary>
        private void Celebrate(MatchResults results, float middle)
        {
            if (results.Stopped) return;
            if (!results.Settings.Teams)
            {
                var winners = results.Ranking.Where(r => r.IsWinner).ToList();
                if (winners.Count == 0) return;
                string text = winners.Count == 1 ? winners[0].Name + " wins!" : "It's a tie!";
                _celebration.Draw(results, new Rect(0, 0, Theme.Width, Theme.Height), null, text, MapLibrary.DisplayTitle(results.Map), Theme.Gold);
                return;
            }
            if (!results.IsFinal) return;
            bool red = results.Winner == Team.Red;
            var half = new Rect(red ? 0 : middle, 0, middle, Theme.Height);
            _celebration.Draw(results, half, Grid(left: !red), ScoreView.TeamResult(results, Room), results.RedPoints + " - " + results.BluePoints, Theme.Of(results.Winner));
        }

        /// <summary>The chat goes away as soon as a map loads and until the end of the replay, which it could spoil.</summary>
        private bool InGame => Following || Room.Phase != RoomPhase.Lobby;

        private void HandleKeys()
        {
            var e = Event.current;
            if (e.type != EventType.KeyDown || e.keyCode != KeyCode.M || GUIUtility.keyboardControl != 0) return;
            ToggleMappool();
            e.Use();
        }

        private void DrawMappool(bool controls)
        {
            const float bar = 64;
            var strip = new Rect(16, Theme.Height - bar - 16, Theme.Width - 32, bar);
            _mappool.Draw(new Rect(40, Top + 8, Theme.Width - 80, strip.y - Top - 26), controls);
            if (!controls) return;
            KeepControls(strip);
            Theme.Glass(strip);
            DrawScenes(strip.x + 12, strip.y + 8);
            if (_scene == Scene.Mappool) _mappool.DrawControls(new Rect(strip.x + ScenesWidth + 30, strip.y + 8, strip.width - ScenesWidth - 42, 48));
        }

        private const float ScenesWidth = 318;
        private static readonly string[] SceneNames = { "Match", "Mappool", "Showcase" };

        private void DrawScenes(float x, float y) =>
            ShowScene((Scene)Theme.Segments(new Rect(x, y, ScenesWidth, 48), SceneNames, (int)_wantedScene, true, 18, Help.Scenes));

        /// <summary>The controls stay while the mouse is over them.</summary>
        private void KeepControls(Rect r)
        {
            if (r.Contains(Event.current.mousePosition)) _controlsUntil = Time.realtimeSinceStartup + ControlsSeconds;
        }

        /// <summary>Replaces the chat during a map.</summary>
        private void DrawRanking(Rect r, List<Entry> all, bool teams)
        {
            Theme.Glass(r);
            if (Event.current.type != EventType.Repaint) return;
            var order = all.Where(e => e.Score != null).Select(e => new LiveScore { Player = e.Score })
                .OrderBy(x => x, new ScoreView.LiveOrder(Rules.WinCondition)).ToList();
            if (order.Count == 0) return;
            int columns = order.Count > 4 ? 2 : 1, lines = (order.Count + columns - 1) / columns;
            float width = (r.width - 32 - (columns - 1) * 12) / columns, height = Mathf.Min(54, (r.height - 24) / lines);
            int size = height > 40 ? 22 : height > 26 ? 18 : 14;
            for (int i = 0; i < order.Count; i++)
            {
                var p = order[i].Player;
                var row = new Rect(r.x + 16 + i / lines * (width + 12), r.y + 12 + i % lines * height, width, height - Mathf.Min(6, height * 0.15f));
                bool isOut = p.Status == PlayStatus.Failed || p.Status == PlayStatus.Forfeit;
                var color = isOut ? Theme.Muted : teams ? Theme.Of(p.Team) : Theme.Text;
                var rank = i == 0 ? Theme.Gold : Theme.Muted;
                Theme.Round(row, Theme.Well);
                Theme.Label(new Rect(row.x + 8, row.y, 36, row.height), (i + 1).ToString(), size, rank, true, TextAnchor.MiddleCenter);
                Theme.Label(new Rect(row.x + 54, row.y, row.width - 210, row.height), p.Name, size, color, true);
                Theme.Label(new Rect(row.xMax - 150, row.y, 136, row.height), Value(p, Rules.WinCondition), size, i == 0 ? Theme.Gold : Theme.Text, true, TextAnchor.MiddleRight);
                Theme.Bar(new Rect(row.x + 54, row.yMax - 4, row.width - 68, 2), p.Score.Progress, color);
            }
        }

        private void DrawHeader(bool teams)
        {
            float middle = Theme.Width / 2, side = middle - 330;
            var rules = Rules;
            Theme.Label(new Rect(middle - 290, 26, 580, 56), _scene == Scene.Mappool ? "Mappool" : Room.Name, _scene == Scene.Mappool ? 46 : 36, Theme.Text, true, TextAnchor.MiddleCenter);
            string details = "Victory: " + Theme.WinConditions[(int)rules.WinCondition];
            if (_scene == Scene.Mappool) details = Room.Name + (teams ? "  ·  Best of " + rules.BestOf : "");
            else if (teams) details = "Best of " + rules.BestOf + "  ·  " + details;
            Theme.Label(new Rect(middle - 290, 84, 580, 32), details, 22, Theme.Muted, false, TextAnchor.MiddleCenter);
            if (!teams) return;
            DrawTeam(new Rect(28, 22, side, 112), Room.Red.Name, _points.Red, rules.PointsToWin, Theme.Fire, true);
            DrawTeam(new Rect(Theme.Width - 28 - side, 22, side, 112), Room.Blue.Name, _points.Blue, rules.PointsToWin, Theme.Ice, false);
        }

        private static void DrawTeam(Rect r, string name, int points, int needed, Color color, bool left)
        {
            var mark = new Rect(left ? r.x : r.xMax - 8, r.y, 8, r.height);
            Theme.Halo(mark, Theme.Fade(color, 0.7f));
            Theme.Fill(mark, color);
            Theme.Label(new Rect(left ? r.x + 24 : r.x, r.y, r.width - 24, 58), name, 46, color, true, left ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
            for (int i = 0; i < needed; i++)
            {
                var box = new Rect(left ? r.x + 24 + i * 44 : r.xMax - 58 - i * 44, r.y + 70, 34, 34);
                bool won = i < points;
                if (won) Theme.Halo(box, Theme.Fade(color, 0.6f));
                Theme.Round(box, won ? color : Theme.Well);
                Theme.Outline(box, won ? Color.white : Theme.Fade(color, 0.6f));
            }
        }

        private static readonly Color TagRed = new Color(0.73f, 0.11f, 0.13f), TagBlue = new Color(0.09f, 0.37f, 0.69f);
        private static readonly Color PointWon = new Color(1, 0.9f, 0.7f), PointLeft = new Color(0.78f, 0.78f, 0.82f), NameText = new Color(0.07f, 0.07f, 0.1f);

        /// <summary>
        /// Header of stream mode: the two teams and their points, straight on the green background. It is the same in the match and the mappool, so
        /// it isn't marked as opaque and stays still during a fade between them.
        /// </summary>
        private void DrawScoreboard()
        {
            int needed = Rules.PointsToWin;
            DrawTeamTag(true, "TEAM RED", Room.Red.Name, _points.Red, needed, TagRed);
            DrawTeamTag(false, "TEAM BLUE", Room.Blue.Name, _points.Blue, needed, TagBlue);
        }

        private static void DrawTeamTag(bool left, string label, string name, int points, int needed, Color color)
        {
            const float margin = 16, height = 52, box = 44, gap = 8;
            float Place(float offset, float width) => Mathf.Round(left ? margin + offset : Theme.Width - margin - offset - width);

            bool named = !string.IsNullOrWhiteSpace(name) && !name.Trim().Equals(label, StringComparison.OrdinalIgnoreCase);
            float y = named ? 22 : 50, tagWidth = Mathf.Round(Theme.TextWidth(label, 32, true)) + 36;
            var tag = new Rect(Place(0, tagWidth), y, tagWidth, height);
            Theme.Fill(tag, color);
            Theme.Label(tag, label, 32, Color.white, true, TextAnchor.MiddleCenter);
            for (int i = 0; i < needed; i++)
            {
                var r = new Rect(Place(tagWidth + 12 + i * (box + gap), box), y + (height - box) / 2, box, box);
                if (i < points) Theme.Fill(r, PointWon);
                else Theme.Frame(r, 4, PointLeft);
            }
            if (!named) return;
            float most = Theme.Width / 2 - 80;
            int size = Theme.SizeToFit(name, most - 32, 34, 24, true);
            float width = Mathf.Min(most, Mathf.Round(Theme.TextWidth(name, size, true)) + 32);
            var plate = new Rect(Place(0, width), y + height + 4, width, height);
            Theme.Fill(plate, Color.white);
            Theme.Label(new Rect(plate.x + 14, plate.y, plate.width - 28, plate.height), name, size, NameText, true, TextAnchor.MiddleCenter);
        }

        // ---- Screens ----

        private void DrawSide(Rect area, List<Entry> side, bool left, int screens)
        {
            var slots = left ? Stage.Left : Stage.Right;
            float aspect = (float)Screen.width / Screen.height;

            // Grid that gives the largest screens; when nearly equal, the widest one wins.
            int columns = 1;
            float width = 0;
            for (int c = screens; c >= 1; c--)
            {
                int rows = (screens + c - 1) / c;
                float w = Mathf.Min((area.width - (c - 1) * Gap) / c, (area.height - (rows - 1) * Gap) / rows * aspect);
                if (w <= width * 1.05f) continue;
                width = w;
                columns = c;
            }
            float height = width / aspect;
            int lines = (screens + columns - 1) / columns;
            float x0 = area.center.x - (columns * width + (columns - 1) * Gap) / 2, y0 = area.center.y - (lines * height + (lines - 1) * Gap) / 2;

            for (int i = 0; i < screens; i++)
            {
                var cell = new Rect(x0 + i % columns * (width + Gap), y0 + i / columns * (height + Gap), width, height);
                Entry entry = null;
                if (!Stage.Active) entry = i < side.Count ? side[i] : null;
                else if (i < slots.Count)
                {
                    entry = side.Find(e => e.Id == slots[i].PlayerId);
                    if (entry != null) entry.Slot = slots[i];
                }
                DrawScreen(cell, entry, left);
                if (entry == null) continue;
                _emotes.Draw(cell, entry.Id);
                bool sending = DrawEmoteBar(cell, entry.Id);
                if (!sending && entry.Slot != null && side.Count > screens) HandleSwap(cell, entry, side, slots.Take(screens));
            }
        }

        /// <summary>Emotes to send to the player whose screen is under the mouse. True if the mouse is over the bar.</summary>
        private bool DrawEmoteBar(Rect cell, int playerId)
        {
            var mouse = Event.current.mousePosition;
            if (!cell.Contains(mouse)) return false;
            if (!ShowsControls)
            {
                _emotes.HandleKeys(playerId); // the keys work without bringing up the controls on the stream
                return false;
            }
            float width = EmoteView.BarWidth(cell.width - 24), height = Mathf.Min(46, width / EmoteView.Count + 4);
            var bar = new Rect(cell.center.x - width / 2, cell.yMax - FooterHeight(cell) - height - 8, width, height);
            KeepControls(bar);
            _emotes.DrawBar(bar, playerId, keys: true);
            return bar.Contains(mouse);
        }

        private static bool IsLarge(Rect screen) => screen.height > 400;
        private static float FooterHeight(Rect screen) => IsLarge(screen) ? 58 : 42;

        private static void HandleSwap(Rect cell, Entry entry, List<Entry> side, IEnumerable<ReplaySlot> shown)
        {
            Theme.Tip(cell, "Click to show another player of this side.");
            if (!Theme.Clicked(cell)) return;
            ShowAnother(entry, side, shown);
        }

        private static void ShowAnother(Entry entry, List<Entry> side, IEnumerable<ReplaySlot> shown)
        {
            var taken = new HashSet<int>(shown.Select(s => s.PlayerId));
            int from = side.IndexOf(entry);
            var next = Enumerable.Range(1, side.Count - 1).Select(i => side[(from + i) % side.Count]).FirstOrDefault(e => !taken.Contains(e.Id));
            if (next != null) entry.Slot.Assign(next.Id);
        }

        private void DrawScreen(Rect r, Entry entry, bool left)
        {
            var color = !Rules.Teams ? Theme.Text : left ? Theme.Fire : Theme.Ice;
            bool large = IsLarge(r);

            // The picture requested here is rendered before the next frame, at the exact size of the screen.
            Texture image = null;
            Theme.MarkOpaque(r);
            Theme.Halo(r, entry == null ? new Color(0, 0, 0, 0.3f) : Theme.Fade(color, Rules.Teams ? 0.3f : 0.15f));
            if (entry?.Slot != null && _match.IsReplaying && Event.current.type == EventType.Repaint)
                image = Stage.Screen(entry.Slot, Mathf.RoundToInt(r.height * Screen.height / Theme.Height));
            if (image == null) DrawPlaceholder(r, entry, large);
            else GUI.DrawTexture(r, image, ScaleMode.StretchToFill, false);
            if (entry == null) return;

            float bar = FooterHeight(r);
            int size = large ? 30 : 23;
            var footer = new Rect(r.x, r.yMax - bar, r.width, bar);
            Theme.Fill(footer, new Color(0, 0, 0, 0.62f));
            bool playing = entry.Score != null && entry.Score.Status > PlayStatus.Loaded;
            float nameWidth = Mathf.Min(Theme.TextWidth(entry.Name, size, true) + 4, playing ? footer.width * 0.36f : footer.width - 24);
            Theme.Label(new Rect(footer.xMax - 12 - nameWidth, footer.y, nameWidth, bar), entry.Name, size, color, true, TextAnchor.MiddleRight);
            if (!playing) return;

            var score = entry.Score.Score;
            bool combo = Rules.WinCondition == WinCondition.MaxCombo;
            string main = Value(entry.Score, Rules.WinCondition);
            float mainWidth = Theme.TextWidth(main, size, true) + 4;
            Theme.Label(new Rect(footer.x + 12, footer.y, mainWidth, bar), main, size, Theme.Gold, true);
            if (entry.Recent != null)
            {
                string second = combo ? Theme.Percent(score.XAccuracy) : score.Combo + "x";
                Theme.Label(new Rect(footer.x + 24 + mainWidth, footer.y, 90, bar), second, size - 5, Theme.Text);
                float x = footer.x + 120 + mainWidth, hits = footer.xMax - 24 - nameWidth - x;
                if (hits > 60) ScoreView.DrawHits(new Rect(x, footer.y + 4, hits, bar - 10), entry.Recent);
            }
            Theme.Bar(new Rect(r.x, r.yMax - 4, r.width, 4), score.Progress, color);

            if (entry.Slot != null && entry.Slot.IsLate)
            {
                var tag = new Rect(r.x + 10, r.y + 10, 190, 32);
                Theme.Glass(tag);
                Theme.Label(tag, "Hits arriving late", 18, Theme.Warn, true, TextAnchor.MiddleCenter);
            }

            if (!IsOut(entry)) return;
            var picture = new Rect(r.x, r.y, r.width, r.height - bar);
            Theme.Fill(picture, new Color(0, 0, 0, 0.5f));
            string text = entry.Score.Status == PlayStatus.Forfeit ? "LEFT" : "OUT AT " + Mathf.FloorToInt(score.Progress * 100) + "%";
            Theme.Label(picture, text, large ? 54 : 38, Theme.Bad, true, TextAnchor.MiddleCenter);
            if (Results != null)
                Theme.Label(new Rect(picture.x + 10, picture.center.y + (large ? 38 : 24), picture.width - 20, 40), FunTitle.Of(Results, entry.Id)?.Text, large ? 32 : 22, Theme.Gold, true, TextAnchor.MiddleCenter);
        }

        private static bool IsOut(Entry entry) =>
            entry.Slot != null ? entry.Slot.IsOut : entry.Score != null && (entry.Score.Status == PlayStatus.Failed || entry.Score.Status == PlayStatus.Forfeit);

        private static string Value(PlayerScore p, WinCondition condition) =>
            condition == WinCondition.MaxCombo ? p.Score.MaxCombo + "x" : Theme.Percent(condition == WinCondition.Accuracy ? p.Score.Accuracy : p.Score.XAccuracy);

        /// <summary>The two planets of the game, while there is no picture.</summary>
        private void DrawPlaceholder(Rect r, Entry entry, bool large)
        {
            Theme.Fill(r, Theme.Fade(Theme.Panel, Theme.Solid ? 1 : 0.6f));
            if (entry != null && IsOut(entry)) return; // the screen already says "OUT"
            float size = r.height * 0.13f, angle = Time.realtimeSinceStartup * 1.6f;
            // In the middle of the visible part: the name of the player fills the bottom of the screen.
            var center = new Vector2(r.center.x, entry == null ? r.center.y : r.y + (r.height - FooterHeight(r)) / 2);
            var fun = entry == null || Results == null ? null : FunTitle.Of(Results, entry.Id);
            if (fun != null) center.y -= r.height * 0.08f; // makes room for the title, so that the whole stays centered
            var offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (r.height * 0.11f);
            float alpha = entry == null ? 0.2f : 1f;
            void Planet(Vector2 at, Color color)
            {
                Theme.Glow(at, size * 1.5f, Theme.Fade(color, 0.45f * alpha), inside: true);
                Theme.Disc(new Rect(at.x - size / 2, at.y - size / 2, size, size), Theme.Fade(color, alpha));
            }
            Planet(center + offset, Theme.Fire);
            Planet(center - offset, Theme.Ice);
            if (entry == null) return;

            string text; var textColor = Theme.Text;
            if (Results != null)
                text = Theme.Percent(entry.Score.Score.Accuracy) + "  ·  X " + Theme.Percent(entry.Score.Score.XAccuracy) + "  ·  " + entry.Score.Score.MaxCombo + "x";
            else (text, textColor) = entry.Member != null ? RoomView.Describe(entry.Member, Room) : ScoreView.Describe(entry.Score.Status);
            float y = center.y + r.height * 0.2f;
            if (fun != null)
            {
                float line = large ? 46 : 30;
                Theme.Label(new Rect(r.x + 10, y, r.width - 20, line), fun.Text, large ? 36 : 23, Theme.Gold, true, TextAnchor.MiddleCenter);
                y += line;
                if (large && fun.Reason.Length > 0)
                {
                    Theme.Label(new Rect(r.x + 10, y, r.width - 20, 28), fun.Reason, 20, Theme.Muted, false, TextAnchor.MiddleCenter);
                    y += 34;
                }
            }
            Theme.Label(new Rect(r.x + 10, y, r.width - 20, large ? 40 : 30), text, large ? 28 : 21, textColor, true, TextAnchor.MiddleCenter);
        }

        // ---- Middle strip: waiting, team scores, result ----

        private void DrawStrip(Rect r, List<Entry> all, bool teams)
        {
            Theme.Glass(r);
            if (Waiting() is string waiting)
            {
                Theme.Label(r, waiting, 30, Theme.Text, true, TextAnchor.MiddleCenter);
                return;
            }
            var scores = all.Where(e => e.Score != null).Select(e => e.Score).ToList();
            if (teams) DrawTeamScores(r, scores);
            else DrawLeaders(r, scores);
        }

        private void DrawTeamScores(Rect r, List<PlayerScore> scores)
        {
            var condition = Rules.WinCondition;
            var results = Results;
            double red = results?.RedScore ?? TeamRules.Score(scores, Team.Red, condition);
            double blue = results?.BlueScore ?? TeamRules.Score(scores, Team.Blue, condition);
            string Format(double value) => condition == WinCondition.MaxCombo ? Math.Round(value).ToString(CultureInfo.InvariantCulture) + "x" : Theme.Percent((float)value);
            Theme.Label(new Rect(r.x + 28, r.y, 300, r.height), Format(red), red > blue ? 50 : 38, Theme.Fire, true);
            Theme.Label(new Rect(r.xMax - 328, r.y, 300, r.height), Format(blue), blue > red ? 50 : 38, Theme.Ice, true, TextAnchor.MiddleRight);

            if (results != null)
            {
                Theme.Label(new Rect(r.x + 340, r.y, r.width - 680, r.height), ScoreView.TeamResult(results, Room), 42, Theme.Of(results.Winner), true, TextAnchor.MiddleCenter);
                return;
            }

            // Lead bar: full at 5 points of accuracy, or at a quarter of the best team's combo.
            double full = condition == WinCondition.MaxCombo ? Math.Max(20, Math.Max(red, blue) / 4) : 0.05;
            float half = r.width / 2 - 350, lead = Mathf.Clamp01((float)(Math.Abs(red - blue) / full)) * half;
            var track = new Rect(r.center.x - half, r.center.y - 9, half * 2, 18);
            Theme.Fill(track, Theme.Line);
            if (red != blue) Theme.Fill(new Rect(red > blue ? r.center.x - lead : r.center.x, track.y, lead, track.height), red > blue ? Theme.Fire : Theme.Ice);
            Theme.Fill(new Rect(r.center.x - 2, track.y - 8, 4, track.height + 16), Theme.Text);
        }

        private void DrawLeaders(Rect r, List<PlayerScore> scores)
        {
            var order = Results != null ? Results.Ranking.Select(x => x.PlayerId)
                : scores.Select(p => new LiveScore { Player = p }).OrderBy(x => x, new ScoreView.LiveOrder(Rules.WinCondition)).Select(x => x.Player.PlayerId);
            var first = order.Take(3).Select(id => scores.Find(p => p.PlayerId == id)).ToList();
            for (int i = 0; i < first.Count; i++)
            {
                var cell = new Rect(r.x + i * r.width / first.Count, r.y, r.width / first.Count, r.height);
                Theme.Label(cell, (i + 1) + ".  " + first[i].Name + "   " + Value(first[i], Rules.WinCondition),
                    i == 0 ? 34 : 26, i == 0 ? Theme.Gold : Theme.Text, i == 0, TextAnchor.MiddleCenter);
            }
        }

        private string Waiting()
        {
            if (_match.IsReplaying || Results != null) return null;
            if (Following)
                return _match.SecondsToGo is double s ? "Starting in " + Mathf.Max(1, Mathf.CeilToInt((float)s)) : "Loading the map…";
            if (Room.Phase == RoomPhase.Loading) return "Players are loading the map…";
            if (Room.Phase == RoomPhase.Playing) return null; // the map is missing here: the live scores remain
            if (_session.StartsAt is float at) return "Starting in " + Mathf.Max(1, Mathf.CeilToInt(at - Time.realtimeSinceStartup));
            var players = Room.Members.Where(m => !m.IsSpectator).ToList();
            if (players.Count == 0) return "Waiting for players";
            if (Room.Map == null) return _mappool.DownloadText ?? "Waiting for the next map";
            if (Room.CanStart) return "Everyone is ready";
            return $"{players.Count(m => m.IsReady)} / {players.Count} players ready";
        }

        // ---- Map ----

        private void DrawMap(Rect r)
        {
            Theme.Glass(r);
            var map = Room.Map;
            if (map == null)
            {
                Theme.Label(r, "No map picked yet", 28, Theme.Muted, true, TextAnchor.MiddleCenter);
                return;
            }
            Theme.Cover(r, _details.Image);
            float x = r.x + 28, w = r.width - 56;
            string title = MapLibrary.DisplayTitle(map);
            Theme.Label(new Rect(x, r.y + 14, w, 46), title, Theme.SizeToFit(title, w, 36, 26, true), Theme.Text, true);
            var credits = MapLibrary.Credits(map);
            for (int i = 0; i < credits.Length; i++) Theme.Label(new Rect(x, r.y + 60 + i * 28, w, 28), credits[i], 21, Theme.Text);

            var rules = Room.Settings;
            var facts = Facts(_details, rules);
            float cell = Mathf.Min(w / facts.Count, 260); // kept close together when the panel takes the full width
            for (int i = 0; i < facts.Count; i++)
            {
                Theme.Label(new Rect(x + i * cell, r.y + 124, cell - 8, 24), facts[i].Item1, 18, Theme.Muted);
                Theme.Label(new Rect(x + i * cell, r.y + 147, cell - 8, 38), facts[i].Item2, 30, Theme.Text, true);
            }
            string text = (rules.NoFail ? "No-fail" : "Elimination") + "  ·  " + Theme.Difficulties[(int)rules.Difficulty] + " judgement  ·  " + Theme.Limits[(int)rules.Limit];
            Theme.Label(new Rect(x, r.yMax - 50, w, 32), text, 20, Theme.Text);
        }

        /// <summary>Known figures of the map, at the speed it is played.</summary>
        private static List<(string Name, string Value)> Facts(MapDetails details, RoomSettings rules)
        {
            var facts = new List<(string, string)>();
            if (details.Bpm > 0) facts.Add(("BPM", Math.Round(details.Bpm * rules.Speed, 1).ToString(CultureInfo.InvariantCulture)));
            if (details.Seconds > 0) facts.Add(("Length", Theme.Time(details.Seconds / rules.Speed)));
            if (details.Tiles > 0) facts.Add(("Tiles", details.Tiles.ToString(CultureInfo.InvariantCulture)));
            if (details.Rating.IsKnown) facts.Add(("Difficulty", details.Rating.Text + " / 10"));
            facts.Add(("Speed", Theme.Speed(rules.Speed)));
            return facts;
        }

        // ---- Controls ----

        private void DrawControls(int screens)
        {
            var r = new Rect(16, GridTop, Theme.Width - 32, 64);
            KeepControls(r);
            Theme.Glass(r, 0.92f);
            float x = r.x + 12, y = r.y + 8;
            DrawScenes(x, y);
            x += ScenesWidth + 18;
            var settings = Main.Settings;

            Theme.HelpLabel(new Rect(x, y, 190, 48), "Screens per team", Help.TournamentScreens, 19);
            int count = settings.TournamentScreens;
            int more = Theme.Stepper(new Rect(x + 190, y, 190, 48), count == 0 ? "Auto (" + screens + ")" : count.ToString(), count > 0, count < Stage.MaxPerSide);
            if (more != 0) ChangeScreens(more);
            x += 400;
            Theme.HelpLabel(new Rect(x, y, 90, 48), "Delay", Help.TournamentDelay, 19);
            int later = Theme.Stepper(new Rect(x + 90, y, 170, 48), settings.TournamentDelay + " s",
                settings.TournamentDelay > MatchRunner.MinTournamentDelay, settings.TournamentDelay < MatchRunner.MaxTournamentDelay);
            if (later != 0) ChangeDelay(later);
            x += 280;

            if (_session.IsHost && Room.Settings.Teams)
            {
                DrawPoints(new Rect(x, y, 170, 48), Team.Red, Room.Red);
                DrawPoints(new Rect(x + 180, y, 170, 48), Team.Blue, Room.Blue);
            }

            DrawStreamBar(r);
            DrawRoomButton(new Rect(r.xMax - 206, y, 190, 48));
        }

        /// <summary>Leave, stop the match or prepare it, depending on the role and the moment.</summary>
        private void DrawRoomButton(Rect button)
        {
            if (!_session.IsHost)
            {
                if (Theme.Button(button, "Leave room", Theme.Line, true, 19)) _session.Send(new LeaveRoom());
            }
            else if (Room.Phase != RoomPhase.Lobby)
            {
                if (Theme.Button(button, "Stop match", Theme.Bad, true, 19)) _session.Send(new StopMatch());
            }
            else if (!Following && Theme.Button(button, "Map and settings", Theme.Ice, true, 19))
                OpenRoomSettings();
        }

        private void OpenRoomSettings()
        {
            if (!_session.IsHost || Following || Room.Phase != RoomPhase.Lobby) return;
            _session.DismissResults();
            Hidden = true;
        }

        private static void ChangeScreens(int delta)
        {
            Main.Settings.TournamentScreens = Mathf.Clamp(Main.Settings.TournamentScreens + delta, 0, Stage.MaxPerSide);
            Main.SaveSettings();
        }

        private static void ChangeDelay(int delta)
        {
            Main.Settings.TournamentDelay = Mathf.Clamp(Main.Settings.TournamentDelay + delta, MatchRunner.MinTournamentDelay, MatchRunner.MaxTournamentDelay);
            Main.SaveSettings();
        }

        /// <summary>No draw during a replay: the roulette would wait behind it.</summary>
        private bool CanSpin => _mappool.CanPutInRoom && !Following;

        /// <summary>Roulette and stream mode, under the main bar.</summary>
        private void DrawStreamBar(Rect main)
        {
            bool reopen = Streaming && !_panel.IsWatched, roulette = _session.IsHost;
            const float check = 190, open = 180, spin = 140, music = 48;
            float width = 24 + check + music + 10 + (reopen ? open + 10 : 0) + (roulette ? spin + 10 : 0) + StartWidth;
            var r = new Rect(main.xMax - width, main.yMax + 8, width, 64);
            KeepControls(r);
            Theme.Glass(r, 0.92f);
            float x = r.x + 12, y = r.y + 8;
            DrawStart(ref x, y);
            if (roulette)
            {
                var button = new Rect(x, y, spin, 48);
                Theme.Tip(button, Help.PoolRoulette);
                if (Theme.Button(button, "Surprise!", Theme.Fire, CanSpin, 19)) _mappool.Spin();
                x += spin + 10;
            }
            if (reopen)
            {
                if (Theme.Button(new Rect(x, y, open, 48), "Open the window", Theme.Ice, true, 19)) OpenPanel();
                x += open + 10;
            }
            RoomView.DrawMusicButton(new Rect(x, y, music, 48));
            x += music + 10;
            var box = new Rect(x, y, check, 48);
            Theme.Tip(box, Help.StreamMode);
            if (Theme.Check(box, "Stream mode", Streaming)) SetStreaming(!Streaming);
        }

        // ---- Start, for the host ----

        private const float StartButton = 150;
        private float _forceUntil;

        /// <summary>The host can start the match, or stop the countdown.</summary>
        private bool OffersStart => _session.IsHost && Room.ManualStart && Room.Phase == RoomPhase.Lobby && !Following;
        private float StartWidth => !OffersStart ? 0 : _session.StartsAt != null ? StartButton + 10 : 2 * (StartButton + 10);

        private void DrawStart(ref float x, float y)
        {
            if (!OffersStart) return;
            var r = new Rect(x, y, StartButton, 48);
            x += StartWidth;
            if (_session.StartsAt != null)
            {
                if (Theme.Button(r, "Cancel start", Theme.Bad, true, 19)) _session.Send(new StartMatch { Cancel = true });
                return;
            }
            Theme.Tip(r, Help.StartMatch);
            if (Theme.Button(r, "Start match", Theme.Good, Room.CanStart, 19)) _session.Send(new StartMatch());
            r.x += StartButton + 10;
            Theme.Tip(r, Help.ForceStart);
            bool sure = Time.realtimeSinceStartup < _forceUntil;
            if (!Theme.Button(r, sure ? "Sure?" : "Force start", sure ? Theme.Bad : Theme.Warn, Room.CanForceStart, 19)) return;
            if (sure) _session.Send(new StartMatch { Force = true });
            _forceUntil = sure ? 0 : Time.realtimeSinceStartup + 3;
        }

        private void DrawPoints(Rect r, Team team, TeamInfo info)
        {
            Theme.Tip(r, Help.TeamPoints);
            int delta = Theme.Stepper(r, info.Points.ToString(), info.Points > 0, info.Points < Room.Settings.PointsToWin);
            Theme.Fill(new Rect(r.x + 60, r.yMax - 6, r.width - 120, 3), Theme.Of(team));
            if (delta != 0) _session.Send(new SetTeamInfo { Team = team, Points = info.Points + delta });
        }
    }
}
