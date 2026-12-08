using HarmonyLib;
using LmpClient.Events;
using LmpClient.Systems.KerbalSys;
using System;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to trigger an event when boarding a vessel
    /// </summary>
    [HarmonyPatch(typeof(KerbalEVA))]
    [HarmonyPatch("proceedAndBoard")]
    public class KerbalEVA_proceedAndBoard
    {
        private static Guid kerbalVesselId = Guid.Empty;
        private static string kerbalName;

        [HarmonyPrefix]
        private static void PrefixProceedAndBoard(KerbalEVA __instance)
        {
            kerbalVesselId = __instance.vessel.id;
            // FORK: lmp-cs21 (e) -- the kerbal's own name (vessel.name is the Unity object's name), and its swap
            // begins before stock moves it from the EVA part to the craft (R4-16)
            kerbalName = __instance.part != null && __instance.part.protoModuleCrew.Count > 0 && __instance.part.protoModuleCrew[0] != null
                ? __instance.part.protoModuleCrew[0].name
                : __instance.vessel.vesselName;
            KerbalSwapWindow.Begin(kerbalName, KerbalSwapWindow.Boarding, kerbalVesselId);
        }

        [HarmonyPostfix]
        private static void PostfixProceedAndBoard(Part p)
        {
            EvaEvent.onCrewEvaBoarded.Fire(kerbalVesselId, kerbalName, p.vessel);
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-08 - lmp-cs21 (e): EVA swaps send the kerbal once (R4-16, r4).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs21-kerbal-status.md sec. 5
//   The prefix names the kerbal by its own name (not the Unity object's) and begins
//   its boarding swap (KerbalSwapWindow) before stock moves it into the craft.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
