using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace TournoiDelom.Game.Tournament
{
    /// <summary>
    /// Stage of the tournament client: a single level, so a single song and exact synchronization, filmed once per player. The player of the game
    /// stays in autoplay as a hidden reference (camera, tiles, effects); each participant has their own planets, visible only on their screen.
    /// </summary>
    public sealed class Stage
    {
        public const int MaxPerSide = 4;

        /// <summary>Without teams, players are split between left and right.</summary>
        public static int LeftCount(int players) => (players + 1) / 2;

        private static readonly Action<scrPlayerManager, scrPlayer[]> SetPlayers =
            AccessTools.MethodDelegate<Action<scrPlayerManager, scrPlayer[]>>(AccessTools.PropertySetter(typeof(scrPlayerManager), nameof(scrPlayerManager.players)));

        private readonly Spectator _spectator;
        private readonly StageCameras _cameras = new StageCameras();
        private readonly List<ReplaySlot> _slots = new List<ReplaySlot>();
        /// <summary>Height requested for each screen: a player, or the stage itself for the main screen of a showcased map.</summary>
        private readonly Dictionary<object, int> _requests = new Dictionary<object, int>();
        private Renderer[] _reference = Array.Empty<Renderer>();
        private bool _attached, _failed, _showcase;

        /// <summary>The level, loaded or loading, is filmed for several screens.</summary>
        public bool Active { get; private set; }
        public IReadOnlyList<ReplaySlot> Left { get; private set; } = Array.Empty<ReplaySlot>();
        public IReadOnlyList<ReplaySlot> Right { get; private set; } = Array.Empty<ReplaySlot>();

        /// <summary>True while a participant moves: what they trigger on the shared level is ignored.</summary>
        internal bool Shielded { get; private set; }
        /// <summary>Participant the game is showing a judgement text for.</summary>
        internal ReplaySlot Writing { get; set; }

        /// <summary>Texts come from a shared pool: each belongs to one screen at a time.</summary>
        internal void OnTextShown(scrHitTextMesh text)
        {
            foreach (var slot in _slots) slot.Disown(text);
            Writing?.Own(text);
        }

        public Stage(Spectator spectator)
        {
            _spectator = spectator;
            Application.onBeforeRender += Render;
        }

        /// <summary>To call before loading the level: the extra planets are created with it.</summary>
        public void Prepare(IEnumerable<int> left, IEnumerable<int> right)
        {
            ReplaySlot[] Create(IEnumerable<int> players) => players.Take(MaxPerSide).Select(id => new ReplaySlot(this, _spectator, id)).ToArray();
            Left = Create(left);
            Right = Create(right);
            _slots.Clear();
            _slots.AddRange(Left);
            _slots.AddRange(Right);
            _requests.Clear();
            _attached = _failed = _showcase = false;
            Active = true;
        }

        /// <summary>A map shown without players: one screen, that of the reference in autoplay.</summary>
        public void PrepareShowcase()
        {
            Prepare(Enumerable.Empty<int>(), Enumerable.Empty<int>());
            _reference = Array.Empty<Renderer>(); // that of the previous map no longer has to be hidden
            _showcase = true;
        }

        public void Close()
        {
            Active = false;
            _requests.Clear();
            _cameras.Restore();
            _cameras.ReleaseTextures();
            if (_attached) SetReferenceVisible(true);
        }

        public void Dispose()
        {
            Close();
            Application.onBeforeRender -= Render;
        }

        // ---- Creating the planets ----

        /// <summary>Right before the game sets up its players. Co-op mode isn't used: it changes the display and stops at 4.</summary>
        internal void BeforePlayersCreated()
        {
            int count = scrPlayerManager.playerCount + (Creates ? _slots.Count : 0);
            if (scrMistakesManager.marginTrackers.Length == count) return;
            scrMistakesManager.marginTrackers = Enumerable.Range(0, count).Select(_ => new scrMarginTracker()).ToArray();
        }

        private bool Creates => Active && ADOBase.sceneName != GCNS.sceneLevelSelect;

        internal void OnPlayersCreated(scrPlayerManager manager)
        {
            _attached = false;
            if (!Creates) return;
            _attached = _showcase;
            if (_slots.Count == 0) return;
            var one = manager.players[0];
            var players = new List<scrPlayer> { one };
            // Players 2 to 4 exist in every scene, inactive; beyond that, copy the second one before it is used.
            var template = manager.allPlayers[1];
            for (int i = 1; i <= _slots.Count; i++)
                players.Add(i < manager.allPlayers.Length ? manager.allPlayers[i] : UnityEngine.Object.Instantiate(template, template.transform.parent));
            SetPlayers(manager, players.ToArray());
            for (int i = 0; i < _slots.Count; i++)
            {
                players[i + 1].Init(i + 1);
                _slots[i].Attach(players[i + 1]);
            }
            _reference = one.GetComponentsInChildren<Renderer>(true);
            _attached = true;
        }

        /// <summary>
        /// Player added by the stage: outside co-op, the game only uses player 0. Stays true for the planets of the previous map while the next one
        /// loads: the game must never take them over.
        /// </summary>
        internal static bool IsExtra(scrPlayer player) => player != null && player.playerID > 0 && !scrController.coopMode;

        // ---- Loop ----

        public void Update()
        {
            _cameras.Restore();
            if (!Active || !_attached) return;
            foreach (var slot in _slots) slot.Update();
        }

        /// <summary>After rendering: the game must find its cameras as it left them.</summary>
        public void EndOfFrame() => _cameras.Restore();

        internal void Step(scrPlayer player)
        {
            if (!Active || !_attached || _failed || player.playerID > _slots.Count) return;
            try { _slots[player.playerID - 1].Step(ADOBase.controller.playerOne); }
            catch (Exception e) { Fail(e); }
        }

        private void Fail(Exception e)
        {
            _failed = true; // scores and panels stay on screen, without a picture
            Main.LogError(e);
        }

        // ---- Screens ----

        /// <summary>Picture of a player's screen, null until the level is ready. To request again on every draw.</summary>
        public Texture Screen(ReplaySlot slot, int pixelHeight) => Request(slot, pixelHeight);

        /// <summary>Same for the screen of a showcased map.</summary>
        public Texture MainScreen(int pixelHeight) => _showcase ? Request(this, pixelHeight) : null;

        private Texture Request(object key, int pixelHeight)
        {
            if (!Active || _failed || !_attached) return null;
            _requests[key] = pixelHeight;
            return _cameras.TextureOf(key);
        }

        private void Render()
        {
            if (!Active || _failed || !_attached || scrCamera.instance == null) return;
            try
            {
                SetReferenceVisible(false);
                foreach (var slot in _slots) slot.SetVisible(false);
                _cameras.Begin();
                foreach (var request in _requests)
                {
                    var slot = request.Key as ReplaySlot;
                    slot?.SetVisible(true);
                    _cameras.Shoot(request.Key, request.Value);
                    slot?.SetVisible(false);
                }
                _cameras.End();
            }
            catch (Exception e) { Fail(e); }
            finally { _requests.Clear(); }
        }

        private void SetReferenceVisible(bool visible)
        {
            foreach (var r in _reference)
                if (r != null) r.forceRenderingOff = !visible;
        }

        // ---- Protecting the shared level ----

        internal IDisposable Shield() => new SharedState(this);

        internal void BeginPlanetUpdate(scrPlanet planet) => Shielded = IsExtra(planet.player);
        internal void EndPlanetUpdate() => Shielded = false;

        /// <summary>Restores the global variables of the game that a moving planet changes.</summary>
        private sealed class SharedState : IDisposable
        {
            private readonly Stage _stage;
            private readonly scrController _c = ADOBase.controller;
            private readonly int _seqId, _easeParts;
            private readonly DG.Tweening.Ease _ease;
            private readonly EasePartBehavior _behavior;
            private readonly bool _gameworld, _penalty, _pressed;

            public SharedState(Stage stage)
            {
                _stage = stage;
                _seqId = _c.currentSeqID;
                _ease = _c.rotationEase;
                _easeParts = _c.rotationEaseParts;
                _behavior = _c.rotationEasePartBehavior;
                _gameworld = _c.gameworld;
                _penalty = _c.multipressPenalty;
                _pressed = _c.multipressAndHasPressedFirstPress;
                stage.Shielded = true;
            }

            public void Dispose()
            {
                _stage.Shielded = false;
                _c.currentSeqID = _seqId;
                _c.rotationEase = _ease;
                _c.rotationEaseParts = _easeParts;
                _c.rotationEasePartBehavior = _behavior;
                _c.gameworld = _gameworld;
                _c.multipressPenalty = _penalty;
                _c.multipressAndHasPressedFirstPress = _pressed;
            }
        }
    }
}
