using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace TournoiDelom.Game.Tournament
{
    /// <summary>
    /// Scène du client tournoi : un seul niveau chargé, donc une seule musique et une synchro exacte, filmé une fois par participant.
    /// Le joueur du jeu reste en autoplay et sert de référence (caméra, tuiles, effets) sans être montré ;
    /// chaque participant a son propre jeu de planètes, visible seulement sur son écran.
    /// </summary>
    public sealed class Stage
    {
        public const int MaxPerSide = 4;

        /// <summary>Sans équipes, les joueurs sont répartis entre la gauche et la droite.</summary>
        public static int LeftCount(int players) => (players + 1) / 2;

        private static readonly Action<scrPlayerManager, scrPlayer[]> SetPlayers =
            AccessTools.MethodDelegate<Action<scrPlayerManager, scrPlayer[]>>(AccessTools.PropertySetter(typeof(scrPlayerManager), nameof(scrPlayerManager.players)));

        private readonly Spectator _spectator;
        private readonly StageCameras _cameras = new StageCameras();
        private readonly List<ReplaySlot> _slots = new List<ReplaySlot>();
        /// <summary>Hauteur demandée pour chaque écran : un participant, ou la scène elle-même pour l'écran principal d'une map montrée.</summary>
        private readonly Dictionary<object, int> _requests = new Dictionary<object, int>();
        private Renderer[] _reference = Array.Empty<Renderer>();
        private bool _attached, _failed, _showcase;

        /// <summary>Le niveau en cours (ou en chargement) est filmé pour plusieurs écrans.</summary>
        public bool Active { get; private set; }
        public IReadOnlyList<ReplaySlot> Left { get; private set; } = Array.Empty<ReplaySlot>();
        public IReadOnlyList<ReplaySlot> Right { get; private set; } = Array.Empty<ReplaySlot>();

        /// <summary>Vrai pendant qu'un participant avance : ce qu'il déclenche sur le niveau commun est ignoré.</summary>
        internal bool Shielded { get; private set; }
        /// <summary>Participant pour qui le jeu affiche un texte de jugement.</summary>
        internal ReplaySlot Writing { get; set; }

        /// <summary>Les textes viennent d'une réserve commune : chacun n'appartient qu'à un écran à la fois.</summary>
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

        /// <summary>À appeler avant de charger le niveau : les planètes supplémentaires sont créées avec lui.</summary>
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

        /// <summary>Une map montrée sans joueurs : un seul écran, celui de la référence en autoplay.</summary>
        public void PrepareShowcase()
        {
            Prepare(Enumerable.Empty<int>(), Enumerable.Empty<int>());
            _reference = Array.Empty<Renderer>(); // celle de la map précédente n'a plus à être masquée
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

        // ---- Création des planètes ----

        /// <summary>Juste avant l'initialisation des joueurs par le jeu. Le mode co-op n'est pas utilisé : il change l'affichage et s'arrête à 4.</summary>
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
            // Les joueurs 2 à 4 existent dans toutes les scènes, inactifs ; au-delà, on copie le deuxième avant qu'il serve.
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
        /// Joueur ajouté par la scène : hors co-op, le jeu lui-même n'utilise que le joueur 0. Reste vrai pour les planètes
        /// de la map précédente pendant que la suivante se charge : le jeu ne doit jamais reprendre la main dessus.
        /// </summary>
        internal static bool IsExtra(scrPlayer player) => player != null && player.playerID > 0 && !scrController.coopMode;

        // ---- Boucle ----

        public void Update()
        {
            _cameras.Restore();
            if (!Active || !_attached) return;
            foreach (var slot in _slots) slot.Update();
        }

        /// <summary>Après l'affichage : le jeu doit retrouver ses caméras telles qu'il les a laissées.</summary>
        public void EndOfFrame() => _cameras.Restore();

        internal void Step(scrPlayer player)
        {
            if (!Active || !_attached || _failed || player.playerID > _slots.Count) return;
            try { _slots[player.playerID - 1].Step(ADOBase.controller.playerOne); }
            catch (Exception e) { Fail(e); }
        }

        private void Fail(Exception e)
        {
            _failed = true; // les scores et les panneaux restent affichés, sans image
            Main.LogError(e);
        }

        // ---- Écrans ----

        /// <summary>Image de l'écran d'un participant, null tant que le niveau n'est pas prêt. À redemander à chaque affichage.</summary>
        public Texture Screen(ReplaySlot slot, int pixelHeight) => Request(slot, pixelHeight);

        /// <summary>Même chose pour l'écran d'une map montrée.</summary>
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

        // ---- Protection du niveau commun ----

        internal IDisposable Shield() => new SharedState(this);

        internal void BeginPlanetUpdate(scrPlanet planet) => Shielded = IsExtra(planet.player);
        internal void EndPlanetUpdate() => Shielded = false;

        /// <summary>Remet en place, à la fin, les variables globales du jeu que modifie l'avancée d'une planète.</summary>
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
