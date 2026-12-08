using HarmonyLib;
using LmpClient.Systems.KerbalSys;
using UnityEngine;

// ReSharper disable All

namespace LmpClient.Harmony
{
    // FORK: lmp-cs21 (e) -- R4-16: a kerbal's EVA swap begins before stock moves it out of the craft
    /// <summary>
    /// Stock FlightEVA.spawnEVA moves the kerbal with Part.RemoveCrewmember (Available) and then
    /// Part.AddCrewmember on the new EVA part (Assigned). The prefix begins the kerbal's swap so neither interim
    /// status is sent; the swap ends when the EVA craft is sent (VesselCrewEvents.CrewEvaReady).
    /// </summary>
    [HarmonyPatch(typeof(FlightEVA))]
    [HarmonyPatch("spawnEVA")]
    [HarmonyPatch(new[] { typeof(ProtoCrewMember), typeof(Part), typeof(Transform), typeof(bool) })]
    public class FlightEVA_spawnEVA
    {
        [HarmonyPrefix]
        private static void PrefixSpawnEva(ProtoCrewMember pCrew, Part fromPart)
        {
            if (pCrew == null || fromPart == null || !fromPart.protoModuleCrew.Contains(pCrew)) return;
            KerbalSwapWindow.Begin(pCrew.name, KerbalSwapWindow.Eva, System.Guid.Empty);
        }

        [HarmonyPostfix]
        private static void PostfixSpawnEva(KerbalEVA __result, ProtoCrewMember pCrew)
        {
            // Stock refused the EVA (no hatch free, ...): the kerbal never moved
            if (__result == null && pCrew != null && pCrew.rosterStatus == ProtoCrewMember.RosterStatus.Assigned)
                KerbalSwapWindow.Cancel(pCrew.name);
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
//   A new file: the prefix begins the kerbal's EVA swap (KerbalSwapWindow); the
//   postfix cancels it when stock refused the EVA.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
