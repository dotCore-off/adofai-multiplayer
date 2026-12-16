using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.Game.Tournament
{
    /// <summary>
    /// Set of planets added to the level to replay the hits of one player. It affects nothing shared: the camera, tiles and effects follow the
    /// reference player (see <see cref="Stage"/>).
    /// </summary>
    public sealed class ReplaySlot
    {
        private static readonly Action<scrPlanet, scrFloor, float> MoveToNextFloor =
            AccessTools.MethodDelegate<Action<scrPlanet, scrFloor, float>>(AccessTools.Method(typeof(scrPlanet), "MoveToNextFloor"));

        private readonly Stage _stage;
        private readonly Spectator _spectator;
        private scrPlayer _player;
        private Renderer[] _renderers = Array.Empty<Renderer>();

        // Judgement texts and crosses shown for this player.
        private readonly List<(scrHitTextMesh Text, Renderer[] Renderers)> _texts = new List<(scrHitTextMesh, Renderer[])>();
        private readonly List<scrMissIndicator> _marks = new List<scrMissIndicator>();

        private int _floor = -1, _shown;
        private bool _resync;

        /// <summary>0 if the screen is free.</summary>
        public int PlayerId { get; private set; }
        /// <summary>Eliminated or gone: their planets have exploded.</summary>
        public bool IsOut { get; private set; }
        /// <summary>Hits arrive too late: the replay moves on without them.</summary>
        public bool IsLate { get; private set; }

        internal ReplaySlot(Stage stage, Spectator spectator, int playerId)
        {
            _stage = stage;
            _spectator = spectator;
            PlayerId = playerId;
        }

        private PlanetarySystem System => _player.planetarySystem;

        internal void Attach(scrPlayer player)
        {
            _player = player;
            _renderers = player.GetComponentsInChildren<Renderer>(true);
        }

        /// <summary>Changes player during a map: the new one starts from where the level is.</summary>
        public void Assign(int playerId)
        {
            if (playerId == PlayerId) return;
            PlayerId = playerId;
            _floor = -1;
            IsLate = false;
            _resync = true;
        }

        // ---- Visibility ----

        internal void SetVisible(bool visible)
        {
            foreach (var r in _renderers)
                if (r != null) r.forceRenderingOff = !visible;
            for (int i = _texts.Count - 1; i >= 0; i--)
            {
                var (text, renderers) = _texts[i];
                if (text == null || text.dead)
                {
                    // The text goes back to the shared pool of the game: everyone must see it again.
                    foreach (var r in renderers) if (r != null) r.forceRenderingOff = false;
                    _texts.RemoveAt(i);
                    continue;
                }
                foreach (var r in renderers) r.forceRenderingOff = !visible;
            }
            for (int i = _marks.Count - 1; i >= 0; i--)
            {
                if (_marks[i] == null) _marks.RemoveAt(i);
                else _marks[i].sprite.forceRenderingOff = !visible;
            }
        }

        internal void Disown(scrHitTextMesh text)
        {
            int i = _texts.FindIndex(t => t.Text == text);
            if (i < 0) return;
            foreach (var r in _texts[i].Renderers) if (r != null) r.forceRenderingOff = false;
            _texts.RemoveAt(i);
        }

        internal void Own(scrHitTextMesh text)
        {
            var renderers = text.GetComponentsInChildren<Renderer>(true)
                .Concat(text.xPerfectBorder.GetComponentsInChildren<Renderer>(true))
                .Concat(text.xPerfectParticle.GetComponentsInChildren<Renderer>(true)).Distinct().ToArray();
            _texts.Add((text, renderers));
        }

        // ---- Replay ----

        /// <summary>Decorations with a hitbox must only touch the reference player.</summary>
        internal void Update()
        {
            if (_player == null) return;
            foreach (var planet in System.allPlanets) planet.hittable = false;
        }

        internal void Step(scrPlayer reference)
        {
            if (_resync)
            {
                _resync = false;
                Resync(reference);
            }
            if (IsOut) return;
            if (!ADOBase.controller.gameworld || reference.currFloor.freeroam || System.chosenPlanet.currfloor.freeroam)
            {
                Mirror(reference); // free section: there are no hits to replay
                return;
            }
            for (int i = 0; i < 16 && StepOnce(); i++) { }
        }

        /// <summary>Moves the planet one tile forward if it is time. False if it has to wait.</summary>
        private bool StepOnce()
        {
            var planet = System.chosenPlanet;
            var floor = planet.currfloor;
            if (floor == null || floor.nextfloor == null) return false;
            if (floor.seqID != _floor)
            {
                _floor = floor.seqID;
                _shown = 0;
            }

            double over = (planet.angle - planet.targetExitAngle) * (System.isCW ? 1 : -1); // > 0: the right time has passed
            double ms = over / Spectator.RadiansPerMs(System.speed);
            var feed = _spectator.FeedOf(PlayerId);
            bool needsHit = !floor.midSpin && !floor.nextfloor.auto;

            if (feed != null && feed.ByFloor.TryGetValue(floor.seqID, out var hits))
            {
                for (; _shown < hits.Count; _shown++)
                {
                    var hit = hits[_shown];
                    if (hit.Ms > ms) return false;
                    if (hit.L)
                    {
                        IsLate = false;
                        Land(planet, floor, hit);
                        return true;
                    }
                    ShowRefused(planet, floor, hit);
                }
            }

            if (needsHit && feed != null && feed.HasEnded && floor.seqID >= feed.LastFloor)
            {
                // Last tile of the player: eliminated by their last hit, or for not pressing during half a turn.
                bool now = feed.Status == PlayStatus.Forfeit ? over > 0 : _shown > 0 || over > Math.PI;
                if (now) Eliminate();
                return false;
            }

            if (over < -0.5 * Math.PI / 180) return false;
            if (needsHit) IsLate = feed == null || (feed.LastFloor <= floor.seqID && feed.Status != PlayStatus.Finished);
            Land(planet, floor, null);
            return true;
        }

        private void Land(scrPlanet planet, scrFloor floor, HitInfo hit)
        {
            var next = floor.nextfloor;
            var landing = next.midSpin && next.numPlanets > 2 ? planet.prev : planet.next;
            float missAngle = (float)(planet.targetExitAngle - planet.angle);
            planet.cachedAngle = planet.angle;
            if (hit?.J == Judgement.Miss && !floor.hideJudgment) Mark(planet.MarkFail(), 3f);

            using (_stage.Shield()) MoveToNextFloor(planet, next, (float)planet.targetExitAngle);
            System.chosenPlanet = landing;
            _player.ClearMisses();
            landing.Update_RefreshAngles();
            if (hit != null && !next.hideJudgment) ShowText(landing, hit, missAngle);
        }

        private void ShowRefused(scrPlanet planet, scrFloor floor, HitInfo hit)
        {
            if (floor.hideJudgment) return;
            _player.missesOnCurrFloor.Add(Mark(planet.MarkMiss()));
            ShowText(planet.next, hit, 0f);
        }

        private scrMissIndicator Mark(scrMissIndicator mark, float blinkSeconds = 0)
        {
            _marks.Add(mark);
            if (blinkSeconds > 0) mark.BlinkForSeconds(blinkSeconds);
            return mark;
        }

        private void ShowText(scrPlanet at, HitInfo hit, float missAngle)
        {
            _stage.Writing = this;
            try { ADOBase.playerManager.hitTextManager.ShowHitText(Spectator.Margin(hit.J), at, missAngle, Mathf.RoundToInt(hit.Ms)); }
            finally { _stage.Writing = null; }
        }

        private void Eliminate()
        {
            IsOut = true;
            IsLate = false;
            foreach (var mark in _player.missesOnCurrFloor) mark.StartBlinking();
            foreach (var planet in System.planetList) planet.Die();
        }

        // ---- Catching up with the reference player ----

        private void Resync(scrPlayer reference)
        {
            IsOut = false;
            _player.ClearMisses();
            foreach (var planet in System.planetList) planet.Rewind();
            Mirror(reference);
            var feed = _spectator.FeedOf(PlayerId);
            if (feed == null || !feed.HasEnded || feed.LastFloor >= reference.currFloor.seqID) return;
            IsOut = true; // already eliminated earlier in the map
            foreach (var planet in System.allPlanets) planet.Destroy();
        }

        private void Mirror(scrPlayer reference)
        {
            var from = reference.planetarySystem;
            scrPlanet Twin(scrPlanet p) => System.allPlanets[from.allPlanets.IndexOf(p)];

            var before = System.planetList.ToList();
            System.planetList.Clear();
            System.planetList.AddRange(from.planetList.Select(Twin));
            System.availablePlanets.Clear();
            System.availablePlanets.AddRange(from.availablePlanets.Select(Twin));
            foreach (var gone in before.Except(System.planetList)) gone.Destroy();
            foreach (var added in System.planetList.Except(before)) added.Rewind();

            System.speed = from.speed;
            System.isCW = from.isCW;
            System.chosenPlanet = Twin(from.chosenPlanet);
            for (int i = 0; i < from.planetList.Count; i++)
            {
                scrPlanet source = from.planetList[i], copy = System.planetList[i];
                copy.SyncPlanetWithAnother(source); // angles and time of the last hit
                copy.planetIndex = i;
                copy.next = System.GetMultiPlanet(i, 1);
                copy.prev = System.GetMultiPlanet(i, -1);
                copy.currfloor = source.currfloor;
                copy.cosmeticRadius = source.cosmeticRadius;
                copy.planetScale = source.planetScale;
                copy.storedPosition = source.storedPosition;
                copy.holdOffsetPos = source.holdOffsetPos;
                copy.transform.position = source.transform.position;
            }
            _floor = -1;
        }
    }
}
