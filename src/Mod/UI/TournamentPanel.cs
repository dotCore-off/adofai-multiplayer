using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TournoiDelom.Game.Tournament;
using TournoiDelom.Game;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>
    /// Mode stream : les commandes de la vue passent dans une fenêtre séparée, et le fond devient vert pour être retiré dans
    /// le logiciel de stream. La fenêtre est une page web servie par le jeu, sur cet ordinateur seulement (voir <see cref="PanelServer"/>).
    /// </summary>
    internal sealed partial class TournamentView
    {
        private const int PanelPort = 7790;
        private const float PublishInterval = 0.15f;
        private const int PanelChatLines = 40;

        private PanelServer _panel;
        private float _nextPublish;
        private (int Id, string Text) _panelNotice;
        private bool _bare;

        /// <summary>Le mode stream est actif. Il ne change rien hors de la vue tournoi.</summary>
        public bool Streaming { get; private set; }
        /// <summary>Les commandes sont dans la fenêtre : plus rien ne doit apparaître dans le jeu. Elles reviennent si elle est fermée.</summary>
        public bool ControlledFromPanel => Streaming && _panel.IsWatched;
        /// <summary>Seuls les écrans des joueurs sont affichés, en plus grand.</summary>
        private bool ScreensOnly => Streaming && _bare;

        /// <summary>La fenêtre demande à revenir à la vue tournoi.</summary>
        public event Action ShowRequested;

        private void SetStreaming(bool on)
        {
            if (on == Streaming) return;
            if (on && _panel == null)
            {
                try
                {
                    if (string.IsNullOrEmpty(Main.Settings.PanelKey))
                    {
                        Main.Settings.PanelKey = PanelServer.NewKey(); // gardée : l'adresse reste valable dans un dock OBS
                        Main.SaveSettings();
                    }
                    _panel = new PanelServer(Main.Settings.PanelKey, PanelPort, PanelFile);
                }
                catch (Exception e)
                {
                    Main.LogError(e);
                    _session.Notify("The stream window could not be opened.");
                    return;
                }
            }
            Streaming = on;
            _nextPublish = 0;
            if (on)
            {
                if (!_panel.IsWatched) OpenPanel();
                return;
            }
            PublishPanel(false);
            _panel.Forget(); // une page restée ouverte (dock OBS) redemande l'état aussitôt
        }

        /// <summary>Edge est présent sur tous les Windows et sait afficher une page comme une simple fenêtre. Sinon, le navigateur habituel.</summary>
        private void OpenPanel()
        {
            try
            {
                string edge = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }
                    .Select(f => Path.Combine(Environment.GetFolderPath(f), "Microsoft", "Edge", "Application", "msedge.exe")).FirstOrDefault(File.Exists);
                if (edge != null) OutsideSteam.Start(edge, "--app=" + _panel.Url + " --window-size=640,1000 --no-first-run");
                else OutsideSteam.Start(_panel.Url);
            }
            catch (Exception e)
            {
                // Surtout pas d'ouverture depuis le jeu : Steam le croirait ouvert tant que le navigateur tourne.
                Main.LogError(e);
                GUIUtility.systemCopyBuffer = _panel.Url;
                _session.Notify("The stream window could not be opened. Its address is copied: paste it in your browser.");
            }
        }

        private static byte[] PanelFile(string name)
        {
            string resource = name == "index.html" ? "Panel.index.html" : name.EndsWith(".png") ? "Emotes." + name.Substring(0, name.Length - 4) : null;
            using (var stream = resource == null ? null : typeof(TournamentView).Assembly.GetManifestResourceStream(resource))
            {
                if (stream == null) return null;
                var bytes = new byte[stream.Length];
                int read = 0;
                while (read < bytes.Length) read += stream.Read(bytes, read, bytes.Length - read);
                return bytes;
            }
        }

        /// <summary>Message au joueur : dans la fenêtre plutôt que sur le stream.</summary>
        public void NotifyPanel(string text) => _panelNotice = (_panelNotice.Id + 1, text);

        /// <param name="shown">La vue tournoi est à l'écran.</param>
        public void UpdatePanel(bool shown)
        {
            if (_panel == null) return;
            while (_panel.TryReceive(out string json))
            {
                try { Execute(JObject.Parse(json)); }
                catch (Exception e) when (e is JsonException || e is FormatException || e is ArgumentException || e is InvalidCastException || e is OverflowException) { Main.LogError(e); }
                _nextPublish = 0;
            }
            if (!Streaming || Time.realtimeSinceStartup < _nextPublish) return;
            _nextPublish = Time.realtimeSinceStartup + PublishInterval;
            PublishPanel(shown);
        }

        private void PublishPanel(bool shown) =>
            _panel.Publish(JsonConvert.SerializeObject(!Streaming ? new { on = false } : Room == null ? (object)new { on = true } : Describe(shown)));

        // ---- État ----

        private static string Hex(Color color) => "#" + ColorUtility.ToHtmlStringRGB(color);

        private object Describe(bool shown)
        {
            var rules = Rules;
            var all = Entries();
            List<Entry> left = Side(all, true, rules.Teams), right = Side(all, false, rules.Teams);
            int screens = ScreensPerSide(left, right);
            object TeamState(TeamInfo team) => new { name = team.Name, points = team.Points };
            string status = Waiting() ?? (Results != null ? "Results" : "Match in progress");
            return new
            {
                on = true,
                room = Room.Name,
                host = _session.IsHost,
                lobby = Room.Phase == RoomPhase.Lobby,
                view = shown,
                status,
                scene = _wantedScene.ToString(),
                showcase = DescribeShowcase(),
                start = OffersStart ? new { ready = Room.CanStart, force = Room.CanForceStart, counting = _session.StartsAt != null } : null,
                bare = _bare,
                music = Main.Settings.MapMusic,
                screens = Main.Settings.TournamentScreens,
                autoScreens = screens,
                delay = Main.Settings.TournamentDelay,
                teams = Room.Settings.Teams ? new { needed = Room.Settings.PointsToWin, red = TeamState(Room.Red), blue = TeamState(Room.Blue) } : null,
                map = MapLibrary.DisplayTitle(Room.Map),
                download = _mappool.DownloadText,
                canSpin = CanSpin,
                canRoom = _mappool.CanPutInRoom,
                players = left.Select(e => Describe(e, left, Stage.Left, screens)).Concat(right.Select(e => Describe(e, right, Stage.Right, screens))).ToList(),
                pool = _mappool.Describe(),
                next = _mappool.NextPick.ToString(),
                editing = _mappool.Editing,
                chat = _session.Chat.Skip(Math.Max(0, _session.Chat.Count - PanelChatLines)).Select(m => new { n = m.PlayerId == 0 ? null : m.Name, t = m.Text, c = Hex(_chat.NameColor(m)) }).ToList(),
                notice = _panelNotice.Text == null ? null : new { id = _panelNotice.Id, text = _panelNotice.Text }
            };
        }

        private object Describe(Entry entry, List<Entry> side, IReadOnlyList<ReplaySlot> slots, int screens)
        {
            var (text, color) = entry.Member != null ? RoomView.Describe(entry.Member, Room) : ScoreView.Describe(entry.Score.Status);
            if (entry.Score?.Status == PlayStatus.Playing) text = Mathf.FloorToInt(entry.Score.Score.Progress * 100) + "%";
            return new
            {
                id = entry.Id,
                name = entry.Name,
                team = (Rules.Teams ? entry.Team : Team.None).ToString(),
                status = text,
                color = Hex(color),
                swap = Stage.Active && side.Count > screens && slots.Take(screens).Any(s => s.PlayerId == entry.Id)
            };
        }

        // ---- Actions ----

        private void Execute(JObject action)
        {
            string name = (string)action["do"];
            int Number(string key) => (int?)action[key] ?? 0;
            bool On(string key) => Number(key) != 0;
            if (name == "stream")
            {
                SetStreaming(On("on"));
                return;
            }
            if (Room == null || !Streaming) return;
            int step = Math.Sign(Number("d"));
            switch (name)
            {
                case "scene":
                    if (Enum.TryParse((string)action["scene"], out Scene scene) && Enum.IsDefined(typeof(Scene), scene)) ShowScene(scene);
                    break;
                case "start": if (OffersStart) _session.Send(new StartMatch { Force = On("force"), Cancel = On("cancel") }); break;
                case "play": if (_showcase.CanPlay && _scene == Scene.Showcase) TogglePlaying(); break;
                case "neighbour": if (_showcase.CanShow && _scene == Scene.Showcase) ShowNeighbour(step); break;
                case "show":
                    var shown = Labels().Find(l => l.Map.Uid == (string)action["map"]).Map;
                    if (shown != null) ShowInShowcase(shown.Map);
                    break;
                case "music":
                    Main.Settings.MapMusic = On("on");
                    Main.SaveSettings();
                    break;
                case "bare": _bare = On("on"); break;
                case "screens": ChangeScreens(step); break;
                case "delay": ChangeDelay(step); break;
                case "points":
                    var team = (string)action["team"] == "red" ? Team.Red : Team.Blue;
                    _session.Send(new SetTeamInfo { Team = team, Points = (team == Team.Red ? Room.Red : Room.Blue).Points + step });
                    break;
                case "emote":
                    int emote = Number("emote");
                    if (Enum.IsDefined(typeof(Emote), emote)) _session.Send(new SendEmote { PlayerId = Number("player"), Emote = (Emote)emote });
                    break;
                case "swap": SwapPlayer(Number("player")); break;
                case "chat": _session.Send(new SendChat { Text = Emojis.Encode((string)action["text"]) }); break;
                case "pool": _mappool.Act((string)action["map"], (string)action["tool"]); break;
                case "next": _mappool.FlipNextPick(); break;
                case "reset": _mappool.ResetPool(); break;
                case "edit":
                    ShowScene(Scene.Mappool);
                    _mappool.ToggleEditing();
                    break;
                case "roulette": if (CanSpin) _mappool.Spin(); break;
                case "settings": OpenRoomSettings(); break;
                case "view": ShowRequested?.Invoke(); break;
                case "stop": _session.Send(new StopMatch()); break;
                case "leave": _session.Send(new LeaveRoom()); break;
            }
        }

        private void SwapPlayer(int playerId)
        {
            var all = Entries();
            List<Entry> left = Side(all, true, Rules.Teams), right = Side(all, false, Rules.Teams);
            int screens = ScreensPerSide(left, right);
            foreach (var (side, slots) in new[] { (left, Stage.Left), (right, Stage.Right) })
            {
                var entry = side.Find(e => e.Id == playerId);
                if (entry == null || !Stage.Active) continue;
                entry.Slot = slots.Take(screens).FirstOrDefault(s => s.PlayerId == playerId);
                if (entry.Slot != null && side.Count > screens) ShowAnother(entry, side, slots.Take(screens));
            }
        }
    }
}
