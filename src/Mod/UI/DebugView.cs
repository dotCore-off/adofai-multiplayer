using System;
using System.Linq;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.UI
{
    /// <summary>
    /// UI preview tool: shows the screens and animations with fake data, without a server or a match. Turned on in the settings of the mod, then
    /// opened with F9.
    /// </summary>
    internal sealed class DebugView
    {
        public const KeyCode Key = KeyCode.F9;
        private const float Width = 300, Line = 38, Step = 42;

        private static readonly (DemoScene Scene, string Name)[] Screens =
        {
            (DemoScene.WaitingRoom, "Room"), (DemoScene.LiveScores, "Live scores"),
            (DemoScene.YouWin, "You win"), (DemoScene.YouLose, "You lose"),
            (DemoScene.TeamWinsMap, "Team wins the map"),
            (DemoScene.TeamWinsMatch, "Team wins the match"),
            (DemoScene.TeamLosesMatch, "Team loses the match")
        };
        private static readonly (DemoScene Scene, string Name)[] Views =
        {
            (DemoScene.ViewWaiting, "Waiting"), (DemoScene.ViewLive, "Live"),
            (DemoScene.ViewMapResult, "Map result"), (DemoScene.ViewNoTeams, "No teams"),
            (DemoScene.ViewRedWins, "Red wins"), (DemoScene.ViewBlueWins, "Blue wins"),
            (DemoScene.ViewMappool, "Mappool"), (DemoScene.ViewShowcase, "Showcase")
        };
        private static readonly string[] RouletteTitles =
        {
            "Some Artist – First Song", "Another Artist – A Rather Long Song Title", "DJ Planet – Orbit", "Two Circles – Round and Round",
            "Some Artist – Fire & Ice", "Nobody – Untitled", "The Tiles – Straight Line", "Official Level"
        };

        private readonly Session _session;
        private readonly EmoteView _emotes;
        private readonly Action<DemoScene> _show;
        private readonly Action _end;
        private DemoServer _demo;
        private DemoScene _scene;
        private int _players = 4;
        private bool _visible;

        public bool IsVisible => _visible && Main.Settings.DebugTools;

        /// <param name="show">Called when a situation is ready.</param>
        /// <param name="end">Called when the preview is over.</param>
        public DebugView(Session session, EmoteView emotes, Action<DemoScene> show, Action end)
        {
            _session = session;
            _emotes = emotes;
            _show = show;
            _end = end;
        }

        public void Update(bool available)
        {
            if (!Main.Settings.DebugTools || !available) _visible = false;
            else if (Input.GetKeyDown(Key)) _visible = !_visible;
            if (!_session.IsDemo) _demo = null;
            else _demo?.Update(Time.realtimeSinceStartupAsDouble);
        }

        private void Show(DemoScene scene)
        {
            _scene = scene;
            if (!_session.IsDemo || _demo == null)
            {
                _demo = new DemoServer(_session.ReceiveDemo);
                _session.StartDemo(_demo.Receive);
            }
            _session.DismissResults();
            _session.Scores.Clear();
            _session.Chat.Clear();
            _demo.Show(scene, _players);
            _show(scene);
        }

        /// <summary>Target of the emotes: yourself on the player screens, otherwise someone at random.</summary>
        private int Target()
        {
            if (!DemoServer.IsTournament(_scene)) return DemoServer.PlayerId;
            var players = _session.Room.Members.Where(m => !m.IsSpectator).ToList();
            return players[UnityEngine.Random.Range(0, players.Count)].Id;
        }

        /// <summary>Drawn on top of everything else, but served first for clicks.</summary>
        public void Draw()
        {
            if (!IsVisible) return;
            bool busy = _session.IsConnected || _session.IsConnecting;
            var r = new Rect(16, 60, Width, busy ? 150 : 782);
            Theme.Round(r, Theme.Panel);
            Theme.Outline(r, Theme.Gold);
            float x = r.x + 14, w = r.width - 28, y = r.y + 10;
            Theme.Label(new Rect(x, y, w, 34), "UI preview", 24, Theme.Gold, true);
            Theme.Label(new Rect(x, y, w, 34), "F9 to hide", 17, Theme.Muted, false, TextAnchor.MiddleRight);
            y += 42;
            if (busy)
            {
                Theme.Paragraph(new Rect(x, y, w, 80), "Disconnect from the server to use the preview.", Theme.Text);
                Swallow(r);
                return;
            }

            Theme.Label(new Rect(x, y, 110, Line), "Players", 20, Theme.Text);
            int delta = Theme.Stepper(new Rect(x + 112, y, w - 112, Line), _players.ToString(), _players > DemoServer.MinPlayers, _players < DemoServer.MaxPlayers);
            if (delta != 0)
            {
                _players += delta;
                if (_session.IsDemo) Show(_scene);
            }
            y += Step + 6;

            y = Group(x, y, w, "Player", Screens);
            y = Group(x, y, w, "Tournament view", Views);

            Theme.Label(new Rect(x, y, w, 26), "Effects", 17, Theme.Muted);
            y += 28;
            if (Theme.Button(new Rect(x, y, w, Line), "Map roulette", Theme.Line, true, 18))
            {
                if (!_session.IsDemo) Show(DemoScene.ViewWaiting);
                _session.DismissResults();
                _session.Send(new SpinRoulette { Titles = RouletteTitles.ToList() });
            }
            y += Step;
            int emote = _emotes.DrawPicker(new Rect(x, y, w, 100));
            if (emote >= 0)
            {
                if (!_session.IsDemo) Show(DemoScene.ViewWaiting);
                _session.Send(new SendEmote { PlayerId = Target(), Emote = (Emote)emote });
            }
            y += 110;

            if (Theme.Button(new Rect(x, y, (w - 8) / 2, Line), "Replay", Theme.Ice, _session.IsDemo, 18)) Show(_scene);
            if (Theme.Button(new Rect(x + (w + 8) / 2, y, (w - 8) / 2, Line), "Close", Theme.Fire, true, 18))
            {
                _visible = false;
                if (_session.IsDemo) _session.Disconnect();
                _demo = null;
                _end();
            }
            Swallow(r);
        }

        private float Group(float x, float y, float w, string title, (DemoScene Scene, string Name)[] scenes)
        {
            Theme.Label(new Rect(x, y, w, 26), title, 17, Theme.Muted);
            y += 28;
            float half = (w - 8) / 2;
            bool second = false;
            foreach (var (scene, name) in scenes)
            {
                // Two per line, except for long names.
                bool wide = name.Length > 12;
                if (wide && second)
                {
                    y += Step;
                    second = false;
                }
                var r = new Rect(second ? x + half + 8 : x, y, wide ? w : half, Line);
                if (Theme.Button(r, name, _session.IsDemo && _scene == scene ? Theme.Gold : Theme.Line, true, 18)) Show(scene);
                if (wide || second) y += Step;
                second = !wide && !second;
            }
            return y + (second ? Step : 0) + 4;
        }

        /// <summary>A click on the panel doesn't reach the screen below.</summary>
        private static void Swallow(Rect r)
        {
            if (Event.current.isMouse && r.Contains(Event.current.mousePosition)) Event.current.Use();
        }
    }
}
