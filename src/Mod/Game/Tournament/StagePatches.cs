using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

#pragma warning disable IDE1006

namespace TournoiDelom.Game.Tournament
{
    /// <summary>Ajoute au niveau les planètes des participants.</summary>
    [HarmonyPatch(typeof(scrPlayerManager), nameof(scrPlayerManager.ControllerAwake))]
    internal static class StagePlayersPatch
    {
        private static void Prefix() => Main.Match.Stage.BeforePlayersCreated();
        private static void Postfix(scrPlayerManager __instance) => Main.Match.Stage.OnPlayersCreated(__instance);
    }

    /// <summary>Les planètes d'un participant suivent ses frappes, pas le clavier ni l'autoplay.</summary>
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

    /// <summary>Pendant un hold, chaque planète déplace la caméra : seule la référence y est autorisée.</summary>
    [HarmonyPatch(typeof(scrPlanet), "Update")]
    internal static class StagePlanetPatch
    {
        private static void Prefix(scrPlanet __instance) => Main.Match.Stage.BeginPlanetUpdate(__instance);
        private static void Finalizer() => Main.Match.Stage.EndPlanetUpdate();
    }

    /// <summary>Effets de l'arrivée sur une tuile, déjà déclenchés par la référence.</summary>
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
