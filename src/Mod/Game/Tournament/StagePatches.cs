using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

#pragma warning disable IDE1006

namespace TournoiDelom.Game.Tournament
{
    /// <summary>Adds the planets of the participants to the level.</summary>
    [HarmonyPatch(typeof(scrPlayerManager), nameof(scrPlayerManager.ControllerAwake))]
    internal static class StagePlayersPatch
    {
        private static void Prefix() => Main.Match.Stage.BeforePlayersCreated();
        private static void Postfix(scrPlayerManager __instance) => Main.Match.Stage.OnPlayersCreated(__instance);
    }

    /// <summary>A participant's planets follow their hits, not the keyboard or autoplay.</summary>
    [HarmonyPatch(typeof(scrPlayer), nameof(scrPlayer.Simulated_PlayerControl_Update))]
    internal static class StageStepPatch
    {
        private static bool Prefix(scrPlayer __instance)
        {
            if (!Stage.IsExtra(__instance)) return true;
            Main.Match.Stage.Step(__instance);
            return false;
        }
    }

    /// <summary>During a hold, every planet moves the camera: only the reference may do so.</summary>
    [HarmonyPatch(typeof(scrPlanet), "Update")]
    internal static class StagePlanetPatch
    {
        private static void Prefix(scrPlanet __instance) => Main.Match.Stage.BeginPlanetUpdate(__instance);
        private static void Finalizer() => Main.Match.Stage.EndPlanetUpdate();
    }

    /// <summary>Effects of landing on a tile, already triggered by the reference.</summary>
    [HarmonyPatch]
    internal static class StageShieldPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(scrFloor), nameof(scrFloor.LightUp));
            yield return AccessTools.Method(typeof(scrFloor), nameof(scrFloor.SetToRandomColor));
            yield return AccessTools.Method(typeof(scrCamera), nameof(scrCamera.RotateSmooth));
            yield return AccessTools.Method(typeof(scrCamera), nameof(scrCamera.SetHoldOffset));
            yield return AccessTools.Method(typeof(scrPlanet), nameof(scrPlanet.DoFFX));
            yield return AccessTools.Method(typeof(scrController), nameof(scrController.OnLandOnPortal));
        }

        private static bool Prefix() => !Main.Match.Stage.Shielded;
    }

    [HarmonyPatch(typeof(scrHitTextMesh), nameof(scrHitTextMesh.Show))]
    internal static class StageTextPatch
    {
        private static void Postfix(scrHitTextMesh __instance) => Main.Match.Stage.OnTextShown(__instance);
    }
}
