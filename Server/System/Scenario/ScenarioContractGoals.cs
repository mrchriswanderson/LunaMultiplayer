using LunaConfigNode.CfgNode;
using Server.Log;
using System.Collections.Generic;
using System.Linq;

namespace Server.System.Scenario
{
    /// <summary>
    /// FORK: R4-89 (r4) -- the goals of an active contract that a game met (or failed) for good are kept: a game shares
    /// such a goal with its contract (LmpClient ContractGoalShare), and the contract-lock holder's game sends its whole
    /// ContractSystem, which may still have the goal open (sent before that game had the goal). Final goal: state
    /// Complete or Failed on a goal that stock disables after the change (disableOnStateChange not False, on it and on
    /// every goal above it). Goals that stock checks again and again are never kept this way.
    /// </summary>
    public partial class ScenarioDataUpdater
    {
        private const string ParamNodeName = "PARAM";

        /// <summary>
        /// An active contract another game sent while the server holds it active: the stored contract stays, and only
        /// the goals that game met or failed for good (and that are still open here) are taken from it.
        /// Returns how many goals were taken.
        /// </summary>
        internal static int TakeFinalGoals(ConfigNode stored, ConfigNode incoming, string guid)
        {
            var taken = CopyFinalGoalStates(incoming, stored, true, true);
            if (taken > 0)
                LunaLog.Debug($"Contract {guid}: {taken} goal(s) met or failed for good in a game: stored");
            return taken;
        }

        /// <summary>
        /// An active contract in a whole ContractSystem a game sent: a goal the server holds as met or failed for good
        /// stays so where that game still has it open. Returns how many goals were kept.
        /// </summary>
        internal static int KeepFinalGoals(ConfigNode stored, ConfigNode incoming, string guid)
        {
            var kept = CopyFinalGoalStates(stored, incoming, true, true);
            if (kept > 0)
                LunaLog.Debug($"Contract {guid}: {kept} goal(s) met or failed for good kept (the game's ContractSystem had them open)");
            return kept;
        }

        /// <summary>
        /// Copies the final goal states of <paramref name="from"/> onto the goals of <paramref name="to"/> that are still
        /// open. The goals are matched in order, level by level; a level whose goals differ in number or name is left alone.
        /// </summary>
        private static int CopyFinalGoalStates(ConfigNode from, ConfigNode to, bool fromChainFinal, bool toChainFinal)
        {
            var fromGoals = Goals(from);
            var toGoals = Goals(to);
            if (fromGoals.Count != toGoals.Count) return 0;
            for (var i = 0; i < fromGoals.Count; i++)
            {
                if (fromGoals[i].GetValue("name")?.Value != toGoals[i].GetValue("name")?.Value) return 0;
            }

            var copied = 0;
            for (var i = 0; i < fromGoals.Count; i++)
            {
                var fromFinalKind = fromChainFinal && DisablesOnStateChange(fromGoals[i]);
                var toFinalKind = toChainFinal && DisablesOnStateChange(toGoals[i]);
                var fromState = fromGoals[i].GetValue("state")?.Value;
                var toState = toGoals[i].GetValue("state")?.Value;

                if (fromFinalKind && toFinalKind && (fromState == "Complete" || fromState == "Failed") && toState == "Incomplete")
                {
                    toGoals[i].UpdateValue("state", fromState);
                    copied++;
                }
                copied += CopyFinalGoalStates(fromGoals[i], toGoals[i], fromFinalKind, toFinalKind);
            }
            return copied;
        }

        private static List<ConfigNode> Goals(ConfigNode node)
        {
            return node.GetAllNodes().Where(n => n.Name == ParamNodeName).ToList();
        }

        /// <summary>Stock saves disableOnStateChange only when it is False; its default is True.</summary>
        private static bool DisablesOnStateChange(ConfigNode goal)
        {
            return goal.GetValue("disableOnStateChange")?.Value?.Trim() != "False";
        }

        /// <summary>
        /// FORK: R4-89 (r4) -- a whole ContractSystem from a game: before it replaces the stored one, the stored final goals
        /// of contracts active on both sides are kept. Called under the ContractSystem lock.
        /// </summary>
        private static void KeepFinalGoalsInScenario(ConfigNode incomingScenario)
        {
            if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue("ContractSystem", out var storedScenario)) return;
            var storedParent = storedScenario.GetNode(ContractsParentNodeName)?.Value;
            var incomingParent = incomingScenario.GetNode(ContractsParentNodeName)?.Value;
            if (storedParent == null || incomingParent == null) return;

            var storedActive = new Dictionary<string, ConfigNode>();
            foreach (var c in storedParent.GetAllNodes())
            {
                if (c.Name != ActiveContractNodeName || c.GetValue("state")?.Value != "Active") continue;
                var guid = c.GetValue("guid")?.Value;
                if (!string.IsNullOrEmpty(guid)) storedActive[guid] = c;
            }
            if (storedActive.Count == 0) return;

            foreach (var c in incomingParent.GetAllNodes())
            {
                if (c.Name != ActiveContractNodeName || c.GetValue("state")?.Value != "Active") continue;
                var guid = c.GetValue("guid")?.Value;
                if (string.IsNullOrEmpty(guid) || !storedActive.TryGetValue(guid, out var stored)) continue;
                KeepFinalGoals(stored, c, guid);
            }
        }
    }
}
//=====================================================================================\
// Fork Change Notes
//-------------------------------------------------------------------------------------/
// 2026-12-09 - R4-89 (r4): new file. The server takes a goal an active contract's game met or failed for good, and keeps
//   it so when a game's whole ContractSystem still has it open.
//-------------------------------------------------------------------------------------/
