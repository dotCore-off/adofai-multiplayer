using System.Linq;
using TournoiDelom.Game;
using TournoiDelom.Game.Tournament;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace TournoiDelom.UI
{
    /// <summary>Chooses the screen to show from the state of the session, and handles opening, notices and input blocking.</summary>
    public sealed class Overlay
    {
        private const float NoticeDuration = 6f;

        private readonly Session _session;
        private readonly MatchRunner _match;
        private readonly MapLibrary _maps;
        private readonly ChatView _chat;
        private readonly LobbyView _lobby;
        private readonly RoomView _room;
        private readonly ScoreView _scores;
        private readonly SpectatorView _spectator;
        private readonly TournamentView _tournament;
        private readonly Backdrop _backdrop = new Backdrop();
        private readonly MapDetails _details;
        private readonly RoomSounds _sounds;
        private readonly EmoteView _emotes;
        private readonly Celebration _celebration;
        private readonly RouletteView _roulette;
        private readonly InviteView _invites;
        private readonly DebugView _debug;
        private readonly SettingsView _settings = new SettingsView();

        private GameObject _blocker;
        private bool _open;
        private string _notice;
        private ChatMessage _chatToast;
        private ChatText _chatToastText;
        private float _noticeUntil, _chatToastUntil;

        public Overlay(Session session, MapLibrary maps, MatchRunner match, WorkshopBrowser workshop, MapRoulette roulette)
        {
            _session = session;
            _match = match;
            _chat = new ChatView(session);
            _details = new MapDetails();
            _maps = maps;
            _sounds = new RoomSounds(session);
            _emotes = new EmoteView(session);
            _celebration = new Celebration(_emotes);
            _roulette = new RouletteView(session);
            _invites = new InviteView(session);
            _lobby = new LobbyView(session, _invites);
            _tournament = new TournamentView(session, match, maps, workshop, roulette, _chat, _details, _backdrop, _emotes, _celebration);
            _room = new RoomView(session, maps, workshop, roulette, _chat, _details, match, _invites, OpenTournament);
            _scores = new ScoreView(session, match, _chat, Close);
            _spectator = new SpectatorView(session, match, _scores, _emotes, _details);
            _debug = new DebugView(session, _emotes, ShowDemo, Close);
            _tournament.ShowRequested += () =>
            {
                OpenTournament();
                _open = true;
            };
            session.Notice += ShowNotice;
            session.ChatReceived += m =>
            {
                if (m.PlayerId == session.PlayerId || (m.PlayerId == 0 && !m.Text.StartsWith(Roll.Prefix))) return;
                _chatToast = m;
                _chatToastText = null;
                _chatToastUntil = Time.realtimeSinceStartup + NoticeDuration;
            };
            session.MatchLoading += m =>
            {
                _open = !m.Players.Contains(session.PlayerId); // player: make room for the level; spectator: scores
                _tournament.Hidden = false;
                _tournament.ShowMatch();
                _sounds.StopNow();
            };
            session.MatchOver += _ => _open = true;
            session.RoomChanged += () =>
            {
                if (session.Room == null) match.PrefersTournament = _tournament.Hidden = false;
            };
        }

        private void ShowDemo(DemoScene scene)
        {
            _session.Update(); // the fake room must exist before choosing the view
            _open = true;
            _match.PrefersTournament = DemoServer.IsTournament(scene);
            _tournament.Hidden = false;
            _tournament.ShowScene(scene == DemoScene.ViewMappool ? TournamentView.Scene.Mappool : scene == DemoScene.ViewShowcase ? TournamentView.Scene.Showcase : TournamentView.Scene.Match);
        }

        private void OpenTournament()
        {
            _match.PrefersTournament = true;
            _tournament.Hidden = false;
        }

        /// <summary>The tournament view fills the screen, between maps as well as during them.</summary>
        private bool ShowsTournament => _session.Room != null && _match.UsesTournamentView && !_tournament.Hidden
            && (Following || (_open && (!_match.IsPlayingOrLoading || _match.IsShowcasing)));

        /// <summary>A match is being followed. A map that is only showcased gives way to everything else.</summary>
        private bool Following => _match.IsSpectating && !_match.IsShowcasing;

        /// <summary>The mod is in charge: the game must get neither keyboard nor mouse.</summary>
        public bool CapturesInput => _match.IsSpectating || ((_open || _debug.IsVisible) && !_match.IsPlayingOrLoading);

        /// <summary>The player finished before the others, and follows the match in the meantime.</summary>
        private bool WaitingForOthers => _match.Phase == LocalPhase.Done;

        public void Update()
        {
            _invites.Update(available: !_match.OwnsLevel);
            _debug.Update(available: !_match.OwnsLevel && !ADOBase.isLevelEditor);
            if (!_open || ShowsTournament || _match.OwnsLevel) _settings.Close();
            if (_settings.IsCapturing) _settings.Capture();
            else if (CapturesInput && GUIUtility.keyboardControl != 0 && Input.GetKeyDown(KeyCode.Escape)) GUIUtility.keyboardControl = 0; // leaves the text field
            else if (WaitingForOthers) _open = true;
            else if (!_match.IsPlayingOrLoading || _match.IsShowcasing)
            {
                if (Main.Settings.OpenKey.Down() && !ADOBase.isLevelEditor) SetOpen(!_open);
                else if (_open && !ShowsTournament && Input.GetKeyDown(KeyCode.Escape))
                {
                    if (_settings.IsOpen) _settings.Close();
                    else if (!_room.HandleEscape()) SetOpen(false);
                }
            }

            if (CapturesInput != (_blocker != null)) ToggleBlocker(CapturesInput);
            _details.Update(_session.Room?.Map, _maps.LevelPath, _maps.Status != MapStatus.Unknown && _maps.Status != MapStatus.Checking, _match.IsReplaying && !_match.IsShowcasing);
            bool tournament = ShowsTournament;
            if (_session.Room != null) _tournament.UpdateShowcase(tournament);
            UpdateMusic(); // after the showcased map: the preview may be its own, and stops as soon as it starts
            if (tournament) _tournament.Update();
            _tournament.UpdatePanel(tournament);
            if (CapturesInput) Cursor.visible = !tournament || _tournament.ShowsControls || _debug.IsVisible;
        }

        /// <summary>
        /// The preview goes with waiting, in the room and in the tournament view, but not with the results, nor with the game once the menu is
        /// closed.
        /// </summary>
        private void UpdateMusic()
        {
            var room = _session.Room;
            if (_match.OwnsLevel) _sounds.Release();
            bool view = ShowsTournament;
            // The tournament view stays on screen after a match: it no longer shows the results once the next map is chosen, nor in the "Showcase"
            // scene.
            bool results = _session.Results is MatchResults last && !(view && (_tournament.IsShowcase || last.Map?.Key != room?.Map?.Key));
            bool waiting = _open && room != null && room.Phase == RoomPhase.Lobby && !results && !_match.OwnsLevel && !_roulette.IsActive && Main.Settings.MapMusic;
            if (!waiting)
            {
                _sounds.Update(null, 0, 1);
                return;
            }
            var (details, speed) = view ? _tournament.MapMusic : (_details, room.Settings.Speed);
            _sounds.Update(details.SongPath, details.PreviewStart, speed);
        }

        /// <summary>Once the frame is fully drawn.</summary>
        public void EndOfFrame() => _tournament.EndOfFrame();

        private void SetOpen(bool open)
        {
            _open = open;
            if (open) Main.Updates.Check();
            if (open && _session.IsConnected && _session.Room == null) _session.Send(new ListRooms());
        }

        private void Close() => _open = false;

        public void SaveMappool() => _tournament.SaveMappool();

        /// <summary>The mod is turned off.</summary>
        public void Dispose()
        {
            _backdrop.Dispose();
            _tournament.Dispose();
            _sounds.Dispose();
            Sprites.Dispose();
            if (_blocker != null) ToggleBlocker(false);
        }

        private void ShowNotice(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            _notice = text;
            _noticeUntil = Time.realtimeSinceStartup + NoticeDuration;
            _tournament.NotifyPanel(text);
            Main.Log(text);
        }

        /// <summary>IMGUI doesn't stop clicks meant for the game buttons: an invisible canvas does.</summary>
        private void ToggleBlocker(bool active)
        {
            if (!active)
            {
                Object.Destroy(_blocker);
                _blocker = null;
                return;
            }
            _blocker = new GameObject("TournoiDelom Blocker", typeof(Canvas), typeof(GraphicRaycaster), typeof(Image));
            Object.DontDestroyOnLoad(_blocker);
            var canvas = _blocker.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            _blocker.GetComponent<Image>().color = Color.clear;
        }

        // ---- Drawing ----

        public void Draw()
        {
            GUI.depth = -100;
            Theme.Begin();
            Theme.Solid = _tournament.Streaming && ShowsTournament;
            Theme.Behind = null; // the tournament view sets its own
            // Drawn last to stay on top, but served first for clicks.
            bool repaint = Event.current.type == EventType.Repaint;
            if (!repaint) _debug.Draw();
            bool spinning = (_open || ShowsTournament) && CapturesInput && !Following && _roulette.IsActive;
            var e = Event.current;
            if (spinning && (e.isMouse || e.isKey || e.type == EventType.ScrollWheel)) e.Use(); // nothing to click under the roulette
            if (ShowsTournament)
            {
                _tournament.Draw();
                SwallowClicks();
            }
            else if (Following)
            {
                _spectator.Draw();
                DrawLoading();
                SwallowClicks();
            }
            else if (_match.IsPlayingOrLoading && !_match.IsShowcasing) DrawInGame();
            else if (_open) DrawMenu();
            else
            {
                DrawHint();
                DrawChatToast();
            }
            DrawOwnEmotes();
            if (spinning) _roulette.Draw();
            DrawNotice();
            Theme.Solid = false;
            if (repaint) _debug.Draw();
            if (!spinning) Theme.DrawTip();
        }

        /// <summary>Emotes received by the local player: large once their map is over, and in game only if they asked for it.</summary>
        private void DrawOwnEmotes()
        {
            if (_session.Room == null || _match.IsSpectating) return;
            if (!_match.IsPlayingOrLoading) _emotes.Draw(new Rect(0, 0, Theme.Width, Theme.Height), _session.PlayerId);
            else if (Main.Settings.EmotesWhilePlaying) _emotes.Draw(new Rect(Theme.Width - 344, Theme.Height - 204, 320, 180), _session.PlayerId);
        }

        private void DrawMenu()
        {
            if (_session.Room != null && _details.Image != null) _backdrop.DrawPicture(_details.Image, Theme.Fire, Theme.Ice);
            else _backdrop.DrawScene();
            float width = Mathf.Min(1640f, Theme.Width - 80f);
            var area = new Rect((Theme.Width - width) / 2, 50, width, Theme.Height - 100);

            if (_settings.IsOpen) _settings.Draw(area);
            else if (_session.Results is MatchResults results)
            {
                _scores.DrawResults(area);
                if (_session.Results != null) Celebrate(results);
            }
            else if (_session.Room == null) _lobby.Draw(area);
            else if (_session.Room.Phase != RoomPhase.Lobby) _scores.DrawLive(area, _session.Scores, chat: _session.Me?.IsSpectator == false);
            else _room.Draw(area);
            if (!_settings.IsOpen)
            {
                var gear = new Rect(Theme.Width - 48, 8, 38, 38);
                _settings.DrawButton(gear);
                if (_session.Room == null && _session.Results == null) DrawUpdate(new Rect(Mathf.Min(area.xMax, gear.x - 12) - 200, 8, 200, 34));
            }
            SwallowClicks();
        }

        private static void DrawUpdate(Rect r)
        {
            var updates = Main.Updates;
            if (updates.Available == null) return;
            if (Theme.Button(r, updates.IsDownloading ? "Downloading…" : "Update to " + updates.Available, Theme.Good, !updates.IsDownloading, 18)) updates.Install();
            Theme.Tip(r, Help.Update);
        }

        /// <summary>Confetti for a win, tomatoes for a loss. Between two teams, only at the end of the match.</summary>
        private void Celebrate(MatchResults results)
        {
            if (results.Stopped) return;
            Rect? screen = new Rect(0, 0, Theme.Width, Theme.Height);
            var mine = results.Ranking.Find(r => r.PlayerId == _session.PlayerId);
            if (results.Settings.Teams)
            {
                if (!results.IsFinal) return;
                bool lost = mine != null && mine.Team != results.Winner;
                _celebration.Draw(results, lost ? null : screen, lost ? screen : null, ScoreView.TeamResult(results, _session.Room), results.RedPoints + " - " + results.BluePoints, Theme.Of(results.Winner));
                return;
            }
            bool won = mine != null ? mine.IsWinner : results.Ranking.Exists(r => r.IsWinner);
            bool last = mine != null && !won && results.Ranking.Count > 1 && mine.Rank == results.Ranking[results.Ranking.Count - 1].Rank;
            _celebration.Draw(results, won ? screen : null, last ? screen : null, null, null, Theme.Gold);
        }

        /// <summary>A click on nothing must not reach anything else, and gives the keyboard back to the shortcuts.</summary>
        private static void SwallowClicks()
        {
            if (Event.current.type != EventType.MouseDown) return;
            GUI.FocusControl(null);
            Event.current.Use();
        }

        private void DrawInGame()
        {
            if (_match.ForfeitPrompt) Pill("Give up this match?   Delete: give up   ·   Escape: keep playing", Theme.Bad);
            else DrawLoading();
        }

        private void DrawLoading()
        {
            if (_match.Phase == LocalPhase.Launching) Pill("Loading the map…", Theme.Ice, 100);
            else if (_match.Phase == LocalPhase.Waiting)
            {
                if (_match.SecondsToGo is double s) Pill("Starting in " + Mathf.Max(1, Mathf.CeilToInt((float)s)), Theme.Good, 100);
                else
                {
                    var players = _session.Scores.Values.Where(x => x.Player.Status != PlayStatus.Forfeit).ToList();
                    if (players.Count > 0 && players.TrueForAll(x => x.Player.Status == PlayStatus.Loaded))
                    {
                        Pill("Waiting for the spectators…", Theme.Ice, 100);
                        return;
                    }
                    string count = players.Count == 0 ? "" : $" ({players.Count(x => x.Player.Status == PlayStatus.Loaded)}/{players.Count})";
                    Pill("Waiting for the other players…" + count, Theme.Ice, 100);
                }
            }
        }

        private void DrawHint()
        {
            if (!ADOBase.isLevelSelect && !ADOBase.isCLS) return;
            string key = Main.Settings.OpenKey.ToString();
            string text = key + "  Multiplayer";
            if (_session.Room != null)
            {
                text += "  ·  " + _session.Room.Name;
                if (_session.StartsAt != null) text += "  ·  starting soon";
                else if (_chat.Unread > 0) text += "  ·  " + _chat.Unread + (_chat.Unread == 1 ? " new message" : " new messages");
            }
            else if (_invites.Found != null) text = key + "  Join room " + _invites.Found.Code;
            float w = Theme.TextWidth(text, 22, true) + 40;
            var r = new Rect(24, Theme.Height - 70, w, 46);
            Theme.Glass(r, 0.85f);
            Theme.Label(r, text, 22, _session.Room != null ? Theme.Ice : _invites.Found != null ? Theme.Good : Theme.Text, true, TextAnchor.MiddleCenter);
        }

        private void DrawChatToast()
        {
            if (_session.Room == null || _chatToast == null || Time.realtimeSinceStartup > _chatToastUntil) return;
            var text = _chatToastText ?? (_chatToastText = new ChatText(null, _chatToast.Name, _chatToast.Text, 660));
            float height = text.Height + 16;
            var r = new Rect(24, Theme.Height - 80 - height, text.Width + 40, height);
            Theme.Glass(r, 0.85f);
            text.Draw(new Vector2(r.x + 20, r.y + 8), Theme.Gold, _chatToast.PlayerId == 0 ? Theme.Gold : Theme.Text);
        }

        private static void Pill(string text, Color color, float y = 40)
        {
            float w = Theme.TextWidth(text, 28, true) + 64;
            var r = new Rect((Theme.Width - w) / 2, y, w, 64);
            Theme.Glass(r, 0.88f);
            Theme.Outline(r, color);
            Theme.Label(r, text, 28, Theme.Text, true, TextAnchor.MiddleCenter);
        }

        private void DrawNotice()
        {
            if (_notice == null || Time.realtimeSinceStartup > _noticeUntil) return;
            if (ShowsTournament && _tournament.ControlledFromPanel) return; // shown in the window, not on the stream
            Pill(_notice, Theme.Warn, _match.IsSpectating ? 100 : Theme.Height - 110);
        }
    }
}
