using System;
using System.Collections.Generic;
using System.Linq;
using TournoiDelom.Game;
using TournoiDelom.Game.Tournament;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>Waiting room: players, map, settings, "Ready". Also holds the map picker of the host.</summary>
    internal sealed class RoomView
    {
        private const float RowHeight = 62f;
        private const float WorkshopRowHeight = 92f;
        private const float MapRowHeight = 68f;
        /// <summary>Difficulty column, on the right of the map lists.</summary>
        private const float RatingWidth = 84f;

        private readonly Session _session;
        private readonly MapLibrary _maps;
        private readonly WorkshopBrowser _workshop;
        private readonly MapRoulette _roulette;
        private readonly InviteView _invites;
        private readonly ChatView _chat;
        private readonly MapDetails _details;
        private readonly MatchRunner _match;
        private readonly Action _openTournament;

        private Vector2 _playersScroll, _mapsScroll, _workshopScroll;
        private bool _picking;
        private enum Tab { Official, Installed, Workshop }
        private Tab _tab = Tab.Installed;
        private string _filter = "", _query = "";
        private readonly MapSortBar _order;
        private readonly Thumbnails _thumbnails = new Thumbnails();

        // Team names being typed by the host, sent after a short pause.
        private readonly string[] _teamNames = new string[2];
        private float _sendNamesAt = float.MaxValue;
        private float _copiedUntil;
        // Proposed new host, waiting for the confirming click.
        private int _nextHost;
        private float _nextHostUntil;

        public RoomView(Session session, MapLibrary maps, WorkshopBrowser workshop, MapRoulette roulette, ChatView chat, MapDetails details, MatchRunner match, InviteView invites, Action openTournament)
        {
            _roulette = roulette;
            _invites = invites;
            _match = match;
            _openTournament = openTournament;
            _session = session;
            _maps = maps;
            _order = new MapSortBar(maps);
            _workshop = workshop;
            _chat = chat;
            _details = details;
            workshop.Selected += () => _picking = false;
        }

        /// <summary>Escape closes the map picker first.</summary>
        public bool HandleEscape()
        {
            bool was = _picking && _session.IsHost;
            _picking = false;
            return was;
        }

        public void Draw(Rect area)
        {
            if (_picking && _session.IsHost) DrawPicker(area);
            else
            {
                _picking = false;
                DrawRoom(area);
            }
        }

        // ---- Room ----

        private void DrawRoom(Rect area)
        {
            var room = _session.Room;
            var me = _session.Me;
            if (me == null) return;

            Theme.Label(new Rect(area.x, area.y, area.width - 608, 56), room.Name, 40, Theme.Text, true);
            DrawCode(new Rect(area.xMax - 298, area.y + 4, 234, 48), room.Id);
            Theme.Label(new Rect(area.xMax - 468, area.y, 150, 56), room.IsPrivate ? "Private" : "Public", 22, Theme.Muted, true, TextAnchor.MiddleRight);
            if (DrawLeaveButton(new Rect(area.xMax - 48, area.y + 4, 48, 48))) _session.Send(new LeaveRoom());

            float side = 640;
            float left = area.width - side - 30, height = area.height - 190, players = Mathf.Round(height * 0.57f);
            DrawPlayers(new Rect(area.x, area.y + 80, left, players), room);
            _chat.Draw(new Rect(area.x, area.y + 100 + players, left, height - players - 20));
            var panel = new Rect(area.xMax - side, area.y + 80, side, 250);
            DrawMap(panel, room);
            DrawSettings(new Rect(area.xMax - side, area.y + 360, side, area.height - 470), room);
            DrawFooter(new Rect(area.x, area.yMax - 80, area.width, 80), room, me);
        }

        internal static bool DrawLeaveButton(Rect r)
        {
            Theme.Tip(r, Help.LeaveRoom);
            return Theme.IconButton(r, Theme.Symbol.Leave, Theme.Bad, size: 24);
        }

        /// <summary>Draws a map at random.</summary>
        internal static bool DrawDiceButton(Rect r, string tip, bool enabled)
        {
            Theme.Tip(r, tip);
            return Theme.IconButton(r, Theme.Symbol.Dice, Theme.Line, enabled, 26);
        }

        /// <summary>Room code: a click copies an invitation link, which also holds the server address.</summary>
        private void DrawCode(Rect r, string code)
        {
            if (Theme.Button(r, "", Theme.Line))
            {
                _invites.Copy(_session.Address, code);
                _copiedUntil = Time.realtimeSinceStartup + 2;
            }
            Theme.Tip(r, Help.Invite);
            bool copied = Time.realtimeSinceStartup < _copiedUntil;
            string text = copied ? "Invite copied!" : "Code " + code;
            var color = copied ? Theme.Good : Theme.Ice;
            const float icon = 22, gap = 10;
            float width = Theme.TextWidth(text, 22, true) + 2, x = r.center.x - (icon + gap + width) / 2;
            Theme.Icon(new Rect(Mathf.Round(x), r.center.y - icon / 2, icon, icon), Theme.Symbol.Copy, color);
            Theme.Label(new Rect(x + icon + gap, r.y, width, r.height), text, 22, color, true);
        }

        private void DrawPlayers(Rect r, RoomInfo room)
        {
            const float margin = 24; // the same for the title, the teams and the lines
            Theme.Glass(r);
            bool teams = room.Settings.Teams, host = _session.IsHost;
            Theme.Label(new Rect(r.x + margin, r.y + 16, 220, 40), $"Players  {room.Members.Count(m => !m.IsTournament)} / {room.MaxPlayers}", 26, Theme.Text, true);
            if (teams) DrawTeams(new Rect(r.x + 250, r.y + 12, r.width - 250 - margin, 46), room);
            var members = teams ? room.Members.OrderBy(m => m.IsSpectator).ThenBy(m => m.Team).ToList() : room.Members;
            var view = new Rect(r.x + margin, r.y + 76, r.width - 2 * margin, r.height - 92);
            Theme.BeginList(view, ref _playersScroll, room.Members.Count * RowHeight - 8);
            for (int i = 0; i < members.Count; i++)
            {
                var m = members[i];
                var row = new Rect(0, i * RowHeight, view.width, RowHeight - 8);
                Theme.Round(row, Theme.Well);
                Theme.Fill(new Rect(row.x + 14, row.y + 14, 5, row.height - 28), m.IsReady ? Theme.Good : m.IsSpectator ? Theme.Ice : Theme.Line);

                if (teams && !m.IsSpectator) DrawTeamSwitch(new Rect(row.x + 30, row.y + 11, 70, row.height - 22), m);
                float indent = teams ? 80 : 0;

                // From right to left: the host's buttons keep their place even on their own line, so that the columns line up.
                float right = row.xMax - 12;
                if (host)
                {
                    float actions = _session.CanSetHost ? CrownWidth + 8 + KickWidth : KickWidth;
                    if (m.Id != _session.PlayerId) DrawHostActions(new Rect(right - actions, row.y + 8, actions, row.height - 16), m);
                    right -= actions + 16;
                }
                Theme.Label(new Rect(right - 76, row.y, 76, row.height), m.PingMs + " ms", 18, Theme.Muted, false, TextAnchor.MiddleRight);
                right -= 86;
                var (text, color) = Describe(m, room);
                float x = row.x + 34 + indent, status = Mathf.Min(280, Theme.TextWidth(text, 22, true) + 2);
                Theme.Label(new Rect(right - status, row.y, status, row.height), text, 22, color, true, TextAnchor.MiddleRight);

                float nameWidth = Mathf.Min(Theme.TextWidth(m.Name, 26, true), right - status - 16 - x - (m.IsHost ? 14 + Theme.BadgeWidth : 0));
                Theme.Label(new Rect(x, row.y, nameWidth, row.height), m.Name, 26, m.Id == _session.PlayerId ? Theme.Ice : Theme.Text, true);
                if (!m.IsHost) continue;
                var badge = new Rect(x + 14 + nameWidth, row.y, Theme.BadgeWidth, row.height);
                Theme.Badge(badge, Theme.Symbol.Crown, Theme.Gold);
                Theme.Tip(badge, Help.Host);
            }
            GUI.EndScrollView();
        }

        private const float CrownWidth = 48, KickWidth = 88;

        /// <summary>Make host (in two clicks, as you can't undo it alone) and kick.</summary>
        private void DrawHostActions(Rect r, MemberInfo m)
        {
            if (_session.CanSetHost && !m.IsTournament)
            {
                bool confirm = _nextHost == m.Id && Time.realtimeSinceStartup < _nextHostUntil;
                var button = new Rect(r.x, r.y, CrownWidth, r.height);
                Theme.Tip(button, confirm ? Help.MakeHostConfirm : Help.MakeHost);
                if (Theme.IconButton(button, confirm ? Theme.Symbol.Check : Theme.Symbol.Crown, confirm ? Theme.Gold : Theme.Line))
                {
                    if (confirm) _session.Send(new SetHost { PlayerId = m.Id });
                    _nextHost = m.Id;
                    _nextHostUntil = confirm ? 0 : Time.realtimeSinceStartup + 3;
                }
            }
            if (Theme.Button(new Rect(r.xMax - KickWidth, r.y, KickWidth, r.height), "Kick", Theme.Line, true, 18))
                _session.Send(new KickPlayer { PlayerId = m.Id });
        }

        private void DrawTeamSwitch(Rect r, MemberInfo m)
        {
            bool red = m.Team == Team.Red;
            string label = red ? "RED" : "BLUE";
            if (!_session.IsHost && m.Id != _session.PlayerId)
            {
                Theme.Label(r, label, 18, Theme.Of(m.Team), true, TextAnchor.MiddleCenter);
                return;
            }
            if (Theme.Button(r, label, Theme.Of(m.Team), true, 17)) _session.Send(new SetTeam { PlayerId = m.Id, Team = red ? Team.Blue : Team.Red });
            Theme.Tip(r, Help.SwitchTeam);
        }

        /// <summary>Team names (which the host can edit) and score of the match.</summary>
        private void DrawTeams(Rect r, RoomInfo room)
        {
            const float score = 110;
            float w = (r.width - score) / 2;
            Theme.Label(new Rect(r.x + w, r.y, score, r.height), room.Red.Points + " - " + room.Blue.Points, 26, Theme.Text, true, TextAnchor.MiddleCenter);
            DrawTeamName(new Rect(r.x, r.y, w, r.height), 0, room.Red, Theme.Fire);
            DrawTeamName(new Rect(r.xMax - w, r.y, w, r.height), 1, room.Blue, Theme.Ice);
            if (Time.realtimeSinceStartup < _sendNamesAt) return;
            _sendNamesAt = float.MaxValue;
            for (int i = 0; i < 2; i++)
            {
                var info = i == 0 ? room.Red : room.Blue;
                string name = _teamNames[i].Trim();
                if (name.Length > 0 && name != info.Name) _session.Send(new SetTeamInfo { Team = i == 0 ? Team.Red : Team.Blue, Name = name, Points = info.Points });
            }
        }

        private void DrawTeamName(Rect r, int index, TeamInfo info, Color color)
        {
            if (!_session.IsHost)
            {
                Theme.Label(r, info.Name, 22, color, true, TextAnchor.MiddleCenter);
                return;
            }
            string id = "team" + index;
            // When not typing, show the name kept by the server.
            if (_teamNames[index] == null || (GUI.GetNameOfFocusedControl() != id && _sendNamesAt == float.MaxValue)) _teamNames[index] = info.Name;
            string edited = Theme.Field(r, id, _teamNames[index], ProtocolInfo.TeamNameMaxLength, "Team name", border: color);
            if (edited == _teamNames[index]) return;
            _teamNames[index] = edited;
            _sendNamesAt = Time.realtimeSinceStartup + 0.8f;
        }

        internal static (string, Color) Describe(MemberInfo m, RoomInfo room)
        {
            if (m.IsTournament)
            {
                if (room.Map != null && m.MapStatus == MapStatus.Downloading) return ("Tournament view  " + Mathf.FloorToInt(m.MapProgress * 100) + "%", Theme.Warn);
                bool missing = room.Map != null && m.MapStatus != MapStatus.Ready;
                return ("Tournament view" + (missing ? " (no map)" : ""), missing ? Theme.Bad : Theme.Ice);
            }
            if (m.IsSpectator) return ("Spectator", Theme.Ice);
            if (m.IsReady) return ("Ready", Theme.Good);
            if (room.Map == null) return ("Waiting", Theme.Muted);
            switch (m.MapStatus)
            {
                case MapStatus.Ready: return ("Not ready", Theme.Warn);
                case MapStatus.Downloading: return ("Downloading " + Mathf.FloorToInt(m.MapProgress * 100) + "%", Theme.Ice);
                case MapStatus.Missing: return ("Map missing", Theme.Bad);
                case MapStatus.DifferentVersion: return ("Different map version", Theme.Bad);
                default: return ("Checking map…", Theme.Muted);
            }
        }

        private void DrawMap(Rect r, RoomInfo room)
        {
            Theme.Glass(r);
            Theme.Cover(r, _details.Image);
            var soft = _details.Image != null ? Theme.Text : Theme.Muted; // gray is hard to read on a picture
            float x = r.x + 28, w = r.width - 56;
            Theme.Label(new Rect(x, r.y + 16, w, 30), "Map", 20, soft);
            Theme.Rating(new Rect(x + 56, r.y + 16, 120, 30), _details.Rating);
            string title = MapLibrary.DisplayTitle(room.Map);
            Theme.Label(new Rect(x, r.y + 45, w, 42), title, Theme.SizeToFit(title, w, 32, 24, true), room.Map == null ? Theme.Muted : Theme.Text, true);
            if (room.Map != null)
            {
                var credits = MapLibrary.Credits(room.Map);
                for (int i = 0; i < credits.Length; i++) Theme.Label(new Rect(x, r.y + 87 + i * 26, w, 26), credits[i], 20, soft);
            }
            if (_details.SongPath != null) DrawMusicButton(new Rect(r.xMax - 28 - 44, r.y + 12, 44, 36));

            if (_session.IsHost)
            {
                var button = new Rect(x, r.yMax - 84, w, 56);
                if (_workshop.Pending != null)
                {
                    DrawPending(button);
                    return;
                }
                if (room.Map != null && _maps.Status != MapStatus.Ready)
                {
                    var (hostText, hostColor) = LocalMapStatus(room);
                    Theme.Label(new Rect(x, r.y + 139, w, 26), hostText, 20, hostColor);
                }
                if (DrawDiceButton(new Rect(button.xMax - button.height, button.y, button.height, button.height), Help.Roulette, !_roulette.IsBusy)) _roulette.SpinInstalled();
                button.width -= button.height + 12;
                if (!Theme.Button(button, _roulette.IsBusy ? "Shuffling…" : room.Map == null ? "Choose a map" : "Change map", Theme.Ice, !_roulette.IsBusy)) return;
                _picking = true;
                _maps.Refresh();
                return;
            }
            var (text, color) = LocalMapStatus(room);
            Theme.Label(new Rect(x, r.yMax - 92, w, 34), text, 20, color);
            if (_maps.Status == MapStatus.Downloading) Theme.Bar(new Rect(x, r.yMax - 48, w, 10), _maps.Progress, Theme.Ice);
        }

        internal static void DrawMusicButton(Rect r)
        {
            bool on = Main.Settings.MapMusic;
            Theme.Tip(r, Help.MapMusic);
            if (!Theme.IconButton(r, on ? Theme.Symbol.Sound : Theme.Symbol.Muted, Theme.Line)) return;
            Main.Settings.MapMusic = !on;
            Main.SaveSettings();
        }

        private (string, Color) LocalMapStatus(RoomInfo room)
        {
            if (room.Map == null) return ("The host hasn't picked a map yet.", Theme.Muted);
            switch (_maps.Status)
            {
                case MapStatus.Ready: return ("Map installed", Theme.Good);
                case MapStatus.Downloading: return ("Downloading from the Workshop…", Theme.Ice);
                case MapStatus.DifferentVersion: return ("Your version of this map differs from the host's.", Theme.Bad);
                case MapStatus.Missing:
                    return (room.Map.Kind == MapKind.Official ? "This level needs a DLC you don't own."
                        : room.Map.WorkshopId == 0 ? "Not a Workshop map: ask the host for it."
                        : "Workshop unavailable: start the game from Steam.", Theme.Bad);
                default: return ("Checking…", Theme.Muted);
            }
        }

        internal static string Subtitle(MapInfo map)
        {
            if (map.Kind == MapKind.Official) return "Official level";
            var parts = new[] { map.Artist, MapLibrary.Byline(map), map.WorkshopId == 0 ? "local" : "Workshop" };
            return string.Join("  ·  ", parts.Where(p => !string.IsNullOrEmpty(p)));
        }

        private void DrawSettings(Rect r, RoomInfo room)
        {
            Theme.Glass(r);
            bool host = _session.IsHost;
            var s = room.Settings;
            var edited = s.Clone();
            float x = r.x + 28, w = r.width - 56, y = r.y + 16, step = Mathf.Min(68f, (r.height - 60) / 7f);
            Theme.Label(new Rect(x, y, w, 30), host ? "Settings (apply to every player)" : "Settings chosen by the host", 20, Theme.Muted);
            y += 40;

            Rect Row(string label, string tip)
            {
                Theme.HelpLabel(new Rect(x, y, 150, 48), label, tip);
                var cell = new Rect(x + 160, y, w - 160, 48);
                y += step;
                return cell;
            }

            edited.WinCondition = (WinCondition)Theme.Segments(Row("Victory", Help.Victory), Theme.WinConditions, (int)s.WinCondition, host, 18, Help.WinConditions);
            edited.NoFail = Theme.Segments(Row("No-fail", Help.NoFail), Theme.OffOn, s.NoFail ? 1 : 0, host, 20, Help.NoFailOptions) == 1;
            var speed = Row("Speed", Help.Speed);
            if (host)
            {
                int delta = Theme.Stepper(speed, Theme.Speed(s.Speed), s.Speed > ProtocolInfo.MinSpeed, s.Speed < ProtocolInfo.MaxSpeed);
                edited.Speed = (float)Math.Round(s.Speed + delta * 0.05f, 2);
            }
            else Theme.Label(speed, Theme.Speed(s.Speed), 22, Theme.Text, true, TextAnchor.MiddleCenter);
            edited.Difficulty = (JudgeDifficulty)Theme.Segments(Row("Difficulty", Help.Difficulty), Theme.Difficulties, (int)s.Difficulty, host, 20, Help.Difficulties);
            edited.Limit = (JudgeLimit)Theme.Segments(Row("Judgement", Help.Limit), Theme.Limits, (int)s.Limit, host, 20, Help.Limits);
            edited.Holds = (HoldRule)Theme.Segments(Row("Holds", Help.Holds), Theme.HoldRules, (int)s.Holds, host, 20, Help.HoldRules);

            var teams = Row("Teams", Help.Teams);
            edited.Teams = Theme.Segments(new Rect(teams.x, teams.y, 170, teams.height), Theme.OffOn, s.Teams ? 1 : 0, host, 20, Help.TeamOptions) == 1;
            if (s.Teams)
            {
                var bestOf = new Rect(teams.x + 182, teams.y, teams.width - 182, teams.height);
                Theme.Tip(bestOf, Help.BestOf);
                if (host) edited.BestOf = s.BestOf + 2 * Theme.Stepper(bestOf, "Best of " + s.BestOf, s.BestOf > 1, s.BestOf < ProtocolInfo.MaxBestOf);
                else Theme.Label(bestOf, "Best of " + s.BestOf, 22, Theme.Text, true, TextAnchor.MiddleCenter);
            }
            if (host && !Same(s, edited)) _session.Send(new SetSettings { Settings = edited });
        }

        private static bool Same(RoomSettings a, RoomSettings b) =>
            a.WinCondition == b.WinCondition && a.NoFail == b.NoFail && Mathf.Approximately(a.Speed, b.Speed)
            && a.Difficulty == b.Difficulty && a.Limit == b.Limit && a.Holds == b.Holds
            && a.Teams == b.Teams && a.BestOf == b.BestOf;

        private static readonly string[] Roles = { "Play", "Spectate" };
        private static readonly Theme.Symbol[] RoleIcons = { Theme.Symbol.Play, Theme.Symbol.Eye };

        private void DrawFooter(Rect r, RoomInfo room, MemberInfo me)
        {
            float x = r.x;
            // A former host who was watching must be able to play again.
            if (me.IsHost || (me.IsSpectator && !me.IsTournament))
            {
                bool spectator = Theme.Segments(new Rect(x, r.y + 10, 340, 60), Roles, me.IsSpectator ? 1 : 0, true, 20, me.IsHost ? Help.Roles : Help.FormerHostRoles, icons: RoleIcons) == 1;
                if (spectator != me.IsSpectator) _session.Send(new SetSpectator { Spectator = spectator });
            }

            var players = room.Members.Where(m => !m.IsSpectator).ToList();
            string status; Color color = Theme.Muted;
            if (_session.StartsAt is float at)
            {
                status = "Starting in " + Mathf.Max(1, Mathf.CeilToInt(at - Time.realtimeSinceStartup));
                color = Theme.Good;
            }
            else if (room.Map == null) status = me.IsHost ? "Choose a map to begin." : "The host is choosing a map.";
            else if (players.Count == 0) status = "Waiting for players.";
            else if (players.TrueForAll(m => m.IsReady))
                status = !room.CanStart ? "Waiting for the tournament view to get the map." : me.IsHost ? "Everyone is ready." : "Everyone is ready. Waiting for the host to start.";
            else status = $"{players.Count(m => m.IsReady)} / {players.Count} ready. " + (!room.ManualStart ? "The map starts when everyone is ready." : me.IsHost ? "" : "The host starts the match.");
            bool starts = me.IsHost && room.ManualStart; // a spectating host has two buttons on the right
            Theme.Label(new Rect(r.x + 360, r.y, r.width - 360 - (starts && me.IsSpectator ? 640 : 360), r.height), status, 22, color, color == Theme.Good, TextAnchor.MiddleCenter);

            var button = new Rect(r.xMax - 340, r.y + 5, 340, 70);
            if (starts)
            {
                DrawStartButton(button, room);
                if (me.IsSpectator) DrawTournamentButton(new Rect(button.x - 290, button.y, 280, button.height));
                return;
            }
            if (me.IsSpectator)
            {
                DrawTournamentButton(button);
                return;
            }
            if (me.IsReady)
            {
                if (Theme.Button(button, "Cancel", Theme.Line, true, 28)) _session.Send(new SetReady { Ready = false });
            }
            else if (Theme.Button(button, "Ready", Theme.Good, room.Map != null && _maps.Status == MapStatus.Ready, 28))
                _session.Send(new SetReady { Ready = true });
        }

        /// <summary>The host has no "Ready" button: they are ready, since they start the match.</summary>
        private void DrawStartButton(Rect r, RoomInfo room)
        {
            if (_session.StartsAt != null)
            {
                if (Theme.Button(r, "Cancel", Theme.Line, true, 28)) _session.Send(new StartMatch { Cancel = true });
                return;
            }
            Theme.Tip(r, Help.StartMatch);
            if (Theme.Button(r, "Start match", Theme.Good, room.CanStart, 28)) _session.Send(new StartMatch());
        }

        private void DrawTournamentButton(Rect r)
        {
            if (_match.PrefersTournament)
            {
                if (Theme.Button(new Rect(r.xMax - 70, r.y, 70, r.height), "Off", Theme.Line, true, 20)) _match.PrefersTournament = false;
                r.width -= 80;
            }
            Theme.Tip(r, Help.TournamentView);
            if (Theme.Button(r, _match.PrefersTournament ? "Back to tournament view" : "Tournament view", Theme.Ice, true, 20)) _openTournament();
        }

        // ---- Map picker (host) ----

        private void DrawPicker(Rect area)
        {
            Theme.Label(new Rect(area.x, area.y, 500, 56), "Choose a map", 40, Theme.Text, true);
            if (Theme.Button(new Rect(area.xMax - 200, area.y + 4, 200, 48), "Back", Theme.Line, true, 20)) _picking = false;

            var tab = (Tab)Theme.Segments(new Rect(area.x, area.y + 80, 460, 56), new[] { "Official", "Installed", "Workshop" }, (int)_tab, true, 20, Help.MapTabs);
            if (tab != _tab) _mapsScroll = Vector2.zero;
            _tab = tab;
            if (_tab == Tab.Workshop)
            {
                DrawWorkshop(area);
                return;
            }
            string filter = Theme.Field(new Rect(area.x + 490, area.y + 80, area.width - 490 - 220, 56), "filter", _filter, 60, "Search a title, an artist, an author");
            var kind = _tab == Tab.Official ? MapKind.Official : MapKind.Custom;
            float bar = MapSortBar.Height(area.width);
            if (_order.DrawLocal(new Rect(area.x, area.y + 150, area.width, bar), kind) || filter != _filter) _mapsScroll = Vector2.zero;
            _filter = filter;
            if (Theme.Button(new Rect(area.xMax - 200, area.y + 80, 200, 56), _maps.IsScanning ? "Reading…" : "Refresh", Theme.Line, !_maps.IsScanning, 20)) _maps.Refresh();

            float top = 162 + bar;
            var list = new Rect(area.x, area.y + top, area.width, area.height - top);
            Theme.Glass(list);
            var maps = _order.Local(kind, _filter);
            if (maps.Count == 0)
            {
                string text = _maps.IsScanning ? "Reading installed maps…"
                    : _filter.Length > 0 || _order.Level > 0 ? "No map matches your search."
                    : "No custom map installed. Get some from the Workshop tab.";
                Theme.Label(list, text, 24, Theme.Muted, false, TextAnchor.MiddleCenter);
                return;
            }

            var view = new Rect(list.x + 16, list.y + 16, list.width - 32, list.height - 32);
            Theme.BeginList(view, ref _mapsScroll, maps.Count * MapRowHeight - 8);
            // Only the visible lines are drawn: a library can hold thousands of maps.
            int first = Mathf.Max(0, Mathf.FloorToInt(_mapsScroll.y / MapRowHeight));
            int last = Mathf.Min(maps.Count - 1, Mathf.CeilToInt((_mapsScroll.y + view.height) / MapRowHeight));
            for (int i = first; i <= last; i++)
            {
                var map = maps[i];
                var row = new Rect(0, i * MapRowHeight, view.width, MapRowHeight - 8);
                bool current = map.Key == _session.Room.Map?.Key;
                Theme.Round(row, current ? Theme.Line : row.Contains(Event.current.mousePosition) ? Theme.Hover : Theme.Well);
                Theme.Label(new Rect(row.x + 20, row.y, row.width * 0.5f - 30, row.height), map.Title, 24, Theme.Text, true);
                Theme.Label(new Rect(row.x + row.width * 0.5f, row.y, row.width * 0.5f - 24 - RatingWidth, row.height), Subtitle(map), 20, Theme.Muted, false, TextAnchor.MiddleRight);
                Theme.Rating(new Rect(row.xMax - RatingWidth, row.y, RatingWidth, row.height), _maps.RatingOf(map));
                if (!Theme.Clicked(row)) continue;
                _session.Send(new SetMap { Map = map });
                _picking = false;
            }
            GUI.EndScrollView();
        }

        private void DrawPending(Rect r)
        {
            var map = _workshop.Pending;
            string percent = _workshop.PendingProgress > 0 ? "  " + Mathf.FloorToInt(_workshop.PendingProgress * 100) + "%" : "";
            Theme.Label(new Rect(r.x, r.y, r.width - 130, 34), "Downloading " + map.Title + percent, 20, Theme.Ice, true);
            Theme.Bar(new Rect(r.x, r.yMax - 12, r.width - 130, 8), _workshop.PendingProgress, Theme.Ice);
            if (Theme.Button(new Rect(r.xMax - 116, r.y + 4, 116, r.height - 8), "Cancel", Theme.Line, true, 19)) _workshop.Cancel();
        }

        private void DrawWorkshop(Rect area)
        {
            var field = new Rect(area.x + 490, area.y + 80, area.width - 490 - 220, 56);
            var e = Event.current;
            bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                && GUI.GetNameOfFocusedControl() == "workshop";
            if (enter) e.Use();
            _query = Theme.Field(field, "workshop", _query, 200, "Search the Workshop, or paste a Workshop link");
            bool search = Theme.Button(new Rect(area.xMax - 200, area.y + 80, 200, 56), "Search", Theme.Ice, true, 22) || enter || !_workshop.HasSearched;

            float bar = MapSortBar.Height(area.width), top = 162 + bar;
            search |= _order.DrawWorkshop(new Rect(area.x, area.y + 150, area.width, bar), _query.Trim().Length > 0);
            if (search)
            {
                _workshopScroll = Vector2.zero;
                _workshop.Search(_query, _order.Sort, _order.Level);
            }

            var status = new Rect(area.x, area.y + top - 4, area.width, 46);
            top += 50;
            if (_workshop.Pending != null) DrawPending(status);
            else if (_workshop.Error != null) Theme.Label(status, _workshop.Error, 20, Theme.Bad);
            else Theme.Label(status, "The map you pick is downloaded for you, then for every player who doesn't have it.", 20, Theme.Muted);

            var list = new Rect(area.x, area.y + top, area.width, area.height - top);
            Theme.Glass(list);
            var maps = _order.Online(_workshop);
            if (maps.Count == 0)
            {
                Theme.Label(list, _workshop.IsLoading ? "Searching…" : "No map found.", 24, Theme.Muted, false, TextAnchor.MiddleCenter);
                return;
            }

            var view = new Rect(list.x + 16, list.y + 16, list.width - 32, list.height - 32);
            float footer = _workshop.HasMore || _workshop.IsLoading ? 70 : 0;
            Theme.BeginList(view, ref _workshopScroll, maps.Count * WorkshopRowHeight - 8 + footer);
            int first = Mathf.Max(0, Mathf.FloorToInt(_workshopScroll.y / WorkshopRowHeight));
            int last = Mathf.Min(maps.Count - 1, Mathf.CeilToInt((_workshopScroll.y + view.height) / WorkshopRowHeight));
            for (int i = first; i <= last; i++) DrawWorkshopRow(new Rect(0, i * WorkshopRowHeight, view.width, WorkshopRowHeight - 8), maps[i]);
            if (footer > 0 && Theme.Button(new Rect(view.width / 2 - 160, maps.Count * WorkshopRowHeight + 6, 320, 54), _workshop.IsLoading ? "Loading…" : "Load more", Theme.Line, !_workshop.IsLoading, 22))
                _workshop.LoadMore(_query, _order.Sort, _order.Level);
            GUI.EndScrollView();
        }

        private void DrawWorkshopRow(Rect row, WorkshopMap map)
        {
            Theme.Round(row, row.Contains(Event.current.mousePosition) ? Theme.Hover : Theme.Well);
            var image = new Rect(row.x + 10, row.y + 6, 128, 72);
            Theme.Fill(image, Theme.Line);
            var thumbnail = _thumbnails.Get(map.PreviewUrl);
            if (thumbnail != null) GUI.DrawTexture(image, thumbnail, ScaleMode.ScaleAndCrop);

            float textWidth = row.width - 160 - 200 - RatingWidth;
            Theme.Label(new Rect(row.x + 158, row.y + 10, textWidth, 36), map.Title, 24, Theme.Text, true);
            string details = map.Subscribers.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " subscribers";
            if (map.Author.Length > 0) details = "by " + map.Author + "  ·  " + details;
            Theme.Label(new Rect(row.x + 158, row.y + 46, textWidth, 28), details, 19, Theme.Muted);

            bool installed = WorkshopBrowser.IsInstalled(map), pending = _workshop.Pending?.Id == map.Id;
            var button = new Rect(row.xMax - 186, row.y + 16, 170, row.height - 32);
            Theme.Rating(new Rect(button.x - RatingWidth, row.y, RatingWidth, row.height), _maps.RatingOf(map));
            if (Theme.Button(button, pending ? "Downloading…" : installed ? "Select" : "Download", installed ? Theme.Good : Theme.Ice, !pending, 20))
                _workshop.Choose(map);
        }
    }
}
