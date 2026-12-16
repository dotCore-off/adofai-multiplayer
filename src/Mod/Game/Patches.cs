using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TournoiDelom.Protocol;
using UnityEngine.UI;

// Noms de paramètres imposés par Harmony.
#pragma warning disable IDE1006

namespace TournoiDelom.Game
{
    // ---------------------------------------------------------------- Déroulement de la partie

    /// <summary>Le niveau est chargé et attend une touche : on le signale au serveur.</summary>
    [HarmonyPatch(typeof(scrPressToStart), nameof(scrPressToStart.ShowText))]
    internal static class PressToStartPatch
    {
        private static void Postfix(Text ___text)
        {
            if (!Main.Match.OwnsLevel) return;
            ___text.text = ""; // remplacé par l'indicateur d'attente du mod
            Main.Match.OnLevelWaiting();
        }
    }

    /// <summary>
    /// Le jeu appelle cette méthode pour démarrer le niveau, recommencer après une mort et quitter après une victoire.
    /// En partie multijoueur, seul le départ commun est autorisé.
    /// </summary>
    [HarmonyPatch(typeof(scrPlayerManager), nameof(scrPlayerManager.AnyValidInputWasTriggered))]
    internal static class AnyInputPatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (!Main.Match.OwnsLevel) return true;
            var controller = ADOBase.controller;
            if (controller == null || controller.isCutscene) return true; // les cinématiques restent passables
            __result = controller.currentState == States.Start && Main.Match.ConsumeGo();
            return false;
        }
    }

    /// <summary>Pas de pause en multijoueur : Échap propose d'abandonner.</summary>
    [HarmonyPatch(typeof(scrController), nameof(scrController.TogglePauseGame))]
    internal static class PausePatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (!Main.Match.OwnsLevel) return true;
            __result = false;
            Main.Match.TogglePrompt();
            return false;
        }
    }

    /// <summary>Alt-tab met le jeu en pause : on l'ignore pendant une partie, sans ouvrir la demande d'abandon.</summary>
    [HarmonyPatch(typeof(scrController), nameof(scrController.OnApplicationPauseCallback))]
    internal static class FocusPausePatch
    {
        private static bool Prefix() => !Main.Match.OwnsLevel;
    }

    [HarmonyPatch(typeof(scrController), nameof(scrController.OnLandOnPortal))]
    internal static class LevelWonPatch
    {
        /// <summary>Cette méthode enregistre la victoire : un spectateur n'a rien gagné.</summary>
        private static bool Prefix() => !Main.Match.IsSpectating;

        private static void Postfix() => Main.Match.OnLevelEnded(PlayStatus.Finished);
    }

    [HarmonyPatch(typeof(scrController), nameof(scrController.FailAction))]
    internal static class LevelFailedPatch
    {
        private static void Postfix() => Main.Match.OnLevelEnded(PlayStatus.Failed);
    }

    // ---------------------------------------------------------------- Mesure des frappes

    [HarmonyPatch(typeof(scrMarginTracker), nameof(scrMarginTracker.AddHit))]
    internal static class HitPatch
    {
        private static void Postfix(scrMarginTracker __instance, HitMargin hit)
        {
            if (Main.Match.Phase != LocalPhase.Playing || Main.Match.IsSpectating) return;
            var player = ADOBase.controller.playerOne;
            if (player.marginTracker != __instance) return;
            // Mêmes conditions que le jeu pour faire avancer la planète (scrPlanet.SwitchChosen).
            bool landed = hit == HitMargin.FailMiss || hit.IsCounted(GCS.hitMarginLimit);
            Main.Match.OnHit(hit, ErrorMs(player), Math.Max(0, player.currFloor.seqID), landed);
        }

        /// <summary>Même calcul que le jeu (scrPlanet.SwitchChosen) : négatif = en avance.</summary>
        private static double ErrorMs(scrPlayer player)
        {
            var system = player.planetarySystem;
            var planet = system.chosenPlanet;
            double direction = system.isCW ? 1 : -1;
            double ms = (planet.cachedAngle - planet.targetExitAngle) * direction / Spectator.RadiansPerMs(system.speed);
            return double.IsNaN(ms) || Math.Abs(ms) > 10000 ? 0 : ms;
        }
    }

    // ---------------------------------------------------------------- Replay d'un joueur chez le spectateur

    [HarmonyPatch(typeof(scrPlanet), nameof(scrPlanet.AutoShouldHitNow))]
    internal static class ReplayTimingPatch
    {
        private static void Postfix(scrPlanet __instance, ref bool __result)
        {
            if (!Main.Match.IsReplaying || Main.Match.Stage.Active || !ADOBase.controller.gameworld) return;
            if (__instance.currfloor.seqID >= ADOBase.lm.listFloors.Count - 1) return;
            __result = Main.Match.Spectator.ShouldHitNow(__instance, __result);
        }
    }

    /// <summary>L'autoplay note tout « X-Perfect » : on affiche le vrai jugement du joueur observé.</summary>
    [HarmonyPatch(typeof(scrHitTextManager), nameof(scrHitTextManager.ShowHitText))]
    internal static class ReplayTextPatch
    {
        private static bool Prefix(ref HitMargin hitMargin, ref int? msDiffNullable)
        {
            if (!Main.Match.IsReplaying) return true;
            if (Main.Match.Stage.Active) return Main.Match.Stage.Writing != null; // la référence joue en silence
            if (hitMargin != HitMargin.XPerfect) return true;
            var hit = Main.Match.Spectator.Current;
            if (hit == null) return false; // tuile passée en autoplay : aucun jugement à montrer
            hitMargin = Spectator.Margin(hit.J);
            msDiffNullable = (int)Math.Round(hit.Ms);
            return true;
        }
    }

    [HarmonyPatch(typeof(scrHitErrorMeter), nameof(scrHitErrorMeter.AddHit))]
    internal static class ReplayErrorMeterPatch
    {
        private static bool Prefix(ref float angleDiff, ref HitMargin hitMargin, ref float marginScale, scrFloor hitFloor)
        {
            if (!Main.Match.IsReplaying) return true;
            var hit = Main.Match.Spectator.Current;
            if (hit == null || hitFloor == null || hit.J == Judgement.Miss) return false;
            angleDiff = (float)(hit.Ms * Spectator.RadiansPerMs(hitFloor.speed));
            hitMargin = Spectator.Margin(hit.J);
            marginScale = (float)hitFloor.marginScale;
            return true;
        }
    }

    /// <summary>Masque la mention « Autoplay ».</summary>
    [HarmonyPatch(typeof(scrShowIfDebug), "Update")]
    internal static class ReplayLabelPatch
    {
        private static void Postfix(Text ___txt)
        {
            if (Main.Match.IsReplaying) ___txt.enabled = false;
        }
    }

    /// <summary>Regarder une partie ne compte pas comme une tentative.</summary>
    [HarmonyPatch]
    internal static class SpectatorAttemptsPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.IncrementWorldAttempts));
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.IncrementCustomWorldAttempts));
        }

        private static bool Prefix() => !Main.Match.IsSpectating;
    }

    // ---------------------------------------------------------------- Paramètres imposés par la room

    [HarmonyPatch(typeof(scrController), nameof(scrController.SetupImportantVariables))]
    internal static class GameplayOptionsPatch
    {
        private static void Postfix(scrController __instance)
        {
            if (!Main.Match.OwnsLevel) return;
            var settings = Main.Match.Settings;
            __instance.strictHoldsSaved = __instance.strictHolds = settings.Holds == HoldRule.Normal;
            __instance.requireHolding = settings.Holds < HoldRule.NoHoldNeeded;
            __instance.freeroamInvulnerability = settings.NoFail;
        }
    }

    /// <summary>Masque le choix de difficulté : celle de la room s'applique.</summary>
    [HarmonyPatch(typeof(scrUIController), nameof(scrUIController.ShowDifficultyContainer))]
    internal static class DifficultyPatch
    {
        private static void Prefix(ref DifficultyUIMode mode)
        {
            if (Main.Match.OwnsLevel) mode = DifficultyUIMode.DontShow;
        }

        private static void Postfix()
        {
            if (Main.Match.OwnsLevel) GCS.difficulty = (Difficulty)Main.Match.Settings.Difficulty;
        }
    }

    /// <summary>Un niveau officiel reprend normalement au dernier checkpoint sauvegardé : jamais en multijoueur.</summary>
    [HarmonyPatch(typeof(scrMistakesManager), nameof(scrMistakesManager.LoadCheckpointProgress))]
    internal static class LoadCheckpointPatch
    {
        private static bool Prefix() => !Main.Match.OwnsLevel;
    }

    /// <summary>Et une partie multijoueur n'écrase ni n'efface le checkpoint solo sauvegardé.</summary>
    [HarmonyPatch]
    internal static class SaveCheckpointPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(scrController), nameof(scrController.SaveProgress));
            yield return AccessTools.Method(typeof(Persistence), nameof(Persistence.DeleteSavedProgress));
        }

        private static bool Prefix() => !Main.Match.OwnsLevel;
    }

    // ---------------------------------------------------------------- Clavier réservé au menu du mod quand il est ouvert

    [HarmonyPatch(typeof(RDInput), nameof(RDInput.GetState))]
    internal static class InputStatePatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (!Main.Overlay.CapturesInput) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(RDInput), nameof(RDInput.GetMain))]
    internal static class InputMainPatch
    {
        private static bool Prefix(ref int __result)
        {
            if (!Main.Overlay.CapturesInput) return true;
            __result = 0;
            return false;
        }
    }

    [HarmonyPatch(typeof(RDInput), nameof(RDInput.GetStateKeys))]
    internal static class InputKeysPatch
    {
        private static bool Prefix(List<AnyKeyCode> keys)
        {
            if (!Main.Overlay.CapturesInput) return true;
            keys.Clear();
            return false;
        }
    }

    /// <summary>Raccourcis clavier lus directement par le jeu (dont Suppr, qui efface une map dans la liste des niveaux custom).</summary>
    [HarmonyPatch(typeof(OptionsPanelsCLS), nameof(OptionsPanelsCLS.CheckInputs))]
    internal static class LevelListShortcutsPatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (!Main.Overlay.CapturesInput) return true;
            __result = true; // « une touche a été traitée » : la liste ignore le reste
            return false;
        }
    }

    [HarmonyPatch(typeof(scnLevelSelect), "JumpAndWipeWithKey")]
    internal static class LevelSelectShortcutsPatch
    {
        private static bool Prefix() => !Main.Overlay.CapturesInput;
    }

    [HarmonyPatch(typeof(PauseMenu), "Update")]
    internal static class PauseMenuPatch
    {
        private static bool Prefix() => !Main.Overlay.CapturesInput;
    }

    [HarmonyPatch(typeof(RDCheatCode), nameof(RDCheatCode.CheckCheatCode))]
    internal static class CheatCodePatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (!Main.Overlay.CapturesInput && !Main.Match.OwnsLevel) return true;
            __result = false;
            return false;
        }
    }
}
