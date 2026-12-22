using LunaConfigNode.CfgNode;
using Server.Log;
using System;
using System.Collections.Generic;
using System.Globalization;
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
        /// FORK: R4-112 (r4) -- unless the received goal list extends the stored one (the same goals in order, more at the
        /// end): a survey point bounced in that game (stock met it and added a goal for the next point). The received
        /// contract is then stored, with the goals the server already holds as final kept so. A received list shorter
        /// than the stored one gives only the goals both have.
        /// Returns the node to store (the stored one, or the received one).
        /// </summary>
        internal static ConfigNode TakeFinalGoals(ConfigNode stored, ConfigNode incoming, string guid)
        {
            var shape = CompareGoalLists(stored, incoming);
            if (shape == GoalListShape.IncomingLonger)
            {
                var kept = CopyFinalGoalStates(stored, incoming, true, true, true);
                var countersKept = KeepLargerCounters(stored, incoming, guid, "the stored count kept");   // FORK: R4-344 (r4)
                LunaLog.Debug($"Contract {guid}: {Goals(incoming).Count} goals received, {Goals(stored).Count} stored: the longer list stored (a survey point moved on), {kept} goal(s) kept met or failed, {countersKept} count(s) kept");
                return incoming;
            }

            var taken = CopyFinalGoalStates(incoming, stored, true, true, shape == GoalListShape.IncomingShorter);
            if (taken > 0)
                LunaLog.Debug($"Contract {guid}: {taken} goal(s) met or failed for good in a game: stored");
            // FORK: R4-344 (r4) -- a goal that counts up while it stays open (a deployed-science share): the larger count is stored
            if (shape != GoalListShape.Different)
                KeepLargerCounters(incoming, stored, guid, "the game's larger count stored");
            return stored;
        }

        /// <summary>
        /// An active contract in a whole ContractSystem a game sent: a goal the server holds as met or failed for good
        /// stays so where that game still has it open.
        /// FORK: R4-112 (r4) -- a goal list never shrinks: when the game's list is a shorter part of the stored one (that
        /// game has not had the stored list's newer goals), the stored contract is kept, with the goals that game met or
        /// failed for good taken. Returns true when the stored contract must replace the game's.
        /// </summary>
        internal static bool KeepFinalGoals(ConfigNode stored, ConfigNode incoming, string guid)
        {
            var shape = CompareGoalLists(stored, incoming);
            if (shape == GoalListShape.IncomingShorter)
            {
                var taken = CopyFinalGoalStates(incoming, stored, true, true, true);
                KeepLargerCounters(incoming, stored, guid, "the game's larger count stored");   // FORK: R4-344 (r4)
                LunaLog.Debug($"Contract {guid}: the game's ContractSystem has {Goals(incoming).Count} goals, {Goals(stored).Count} stored: the stored contract kept ({taken} goal(s) met or failed there taken)");
                return true;
            }

            var kept = CopyFinalGoalStates(stored, incoming, true, true, shape == GoalListShape.IncomingLonger);
            if (kept > 0)
                LunaLog.Debug($"Contract {guid}: {kept} goal(s) met or failed for good kept (the game's ContractSystem had them open)");
            // FORK: R4-344 (r4) -- the game's ContractSystem has a smaller count (it did not see the sends another game
            //   counted): the stored count is kept
            if (shape != GoalListShape.Different)
                KeepLargerCounters(stored, incoming, guid, "the stored larger count kept (the game's ContractSystem had less)");
            return false;
        }

        /// <summary>
        /// FORK: R4-344 (r4) -- goals that count up while they stay open, and the values that count: a deployed-science
        /// contract's goal (CollectDeployedScience) adds each station send to scienceCollected and is met when the share is
        /// reached. The count changes only in the game that saw the send, while the goal stays Incomplete, so the final-goal
        /// rule (R4-89) never took it, and every rejoin loaded the server's 0. A count never goes down: the larger is kept.
        /// </summary>
        private static readonly Dictionary<string, string[]> GoalCounters = new Dictionary<string, string[]>
        {
            { "CollectDeployedScience", new[] { "scienceCollected" } },
        };

        /// <summary>
        /// FORK: R4-344 (r4) -- copies onto <paramref name="to"/> each count (<see cref="GoalCounters"/>) that is larger in
        /// <paramref name="from"/>, on the goals both lists have (matched in order, level by level; a level whose goals
        /// differ in name is left alone). Only open goals of the receiving side are changed. Returns how many were copied.
        /// </summary>
        internal static int KeepLargerCounters(ConfigNode from, ConfigNode to, string guid, string what)
        {
            var fromGoals = Goals(from);
            var toGoals = Goals(to);
            var n = Math.Min(fromGoals.Count, toGoals.Count);
            for (var i = 0; i < n; i++)
            {
                if (fromGoals[i].GetValue("name")?.Value != toGoals[i].GetValue("name")?.Value) return 0;
            }

            var copied = 0;
            for (var i = 0; i < n; i++)
            {
                var name = toGoals[i].GetValue("name")?.Value;
                if (name != null && GoalCounters.TryGetValue(name, out var keys) && toGoals[i].GetValue("state")?.Value == "Incomplete")
                {
                    foreach (var key in keys)
                    {
                        var fromText = fromGoals[i].GetValue(key)?.Value;
                        var toText = toGoals[i].GetValue(key)?.Value;
                        if (!TryCount(fromText, out var fromCount) || !TryCount(toText, out var toCount) || fromCount <= toCount) continue;
                        toGoals[i].UpdateValue(key, fromText.Trim());
                        copied++;
                        LunaLog.Debug($"Contract {guid}: goal {name} {key} {toText.Trim()} -> {fromText.Trim()} ({what})");
                    }
                }
                copied += KeepLargerCounters(fromGoals[i], toGoals[i], guid, what);
            }
            return copied;
        }

        private static bool TryCount(string text, out double count)
        {
            count = 0;
            return text != null && double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out count) &&
                   !double.IsNaN(count) && !double.IsInfinity(count);
        }

        /// <summary>FORK: R4-112 (r4) -- two copies of one contract's goal list.</summary>
        private enum GoalListShape { Same, IncomingLonger, IncomingShorter, Different }

        /// <summary>
        /// FORK: R4-112 (r4) -- the top-level goals both lists have must match by name, and their goals below them too
        /// (level by level); then the lists are the same, or one extends the other.
        /// </summary>
        private static GoalListShape CompareGoalLists(ConfigNode stored, ConfigNode incoming)
        {
            var s = Goals(stored);
            var i = Goals(incoming);
            var n = Math.Min(s.Count, i.Count);
            for (var k = 0; k < n; k++)
            {
                if (!SameGoalTree(s[k], i[k])) return GoalListShape.Different;
            }
            if (s.Count == i.Count) return GoalListShape.Same;
            return i.Count > s.Count ? GoalListShape.IncomingLonger : GoalListShape.IncomingShorter;
        }

        private static bool SameGoalTree(ConfigNode a, ConfigNode b)
        {
            if (a.GetValue("name")?.Value != b.GetValue("name")?.Value) return false;
            var ac = Goals(a);
            var bc = Goals(b);
            if (ac.Count != bc.Count) return false;
            for (var k = 0; k < ac.Count; k++)
            {
                if (!SameGoalTree(ac[k], bc[k])) return false;
            }
            return true;
        }

        /// <summary>
        /// Copies the final goal states of <paramref name="from"/> onto the goals of <paramref name="to"/> that are still
        /// open. The goals are matched in order, level by level; a level whose goals differ in number or name is left alone.
        /// FORK: R4-112 (r4) -- with <paramref name="commonPart"/> the top level may differ in number: only the goals both
        /// have are matched (CompareGoalLists has checked them).
        /// </summary>
        private static int CopyFinalGoalStates(ConfigNode from, ConfigNode to, bool fromChainFinal, bool toChainFinal, bool commonPart = false)
        {
            var fromGoals = Goals(from);
            var toGoals = Goals(to);
            if (!commonPart && fromGoals.Count != toGoals.Count) return 0;
            var n = Math.Min(fromGoals.Count, toGoals.Count);
            for (var i = 0; i < n; i++)
            {
                if (fromGoals[i].GetValue("name")?.Value != toGoals[i].GetValue("name")?.Value) return 0;
            }

            var copied = 0;
            for (var i = 0; i < n; i++)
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

            // FORK: R4-112 (r4) -- a contract whose stored goal list is longer than the game's replaces the game's copy
            var children = incomingParent.GetAllNodes().ToList();
            var replaced = 0;
            for (var k = 0; k < children.Count; k++)
            {
                var c = children[k];
                if (c.Name != ActiveContractNodeName || c.GetValue("state")?.Value != "Active") continue;
                var guid = c.GetValue("guid")?.Value;
                if (string.IsNullOrEmpty(guid) || !storedActive.TryGetValue(guid, out var stored)) continue;
                if (!KeepFinalGoals(stored, c, guid)) continue;
                children[k] = stored;
                replaced++;
            }
            if (replaced == 0) return;
            RebuildContractsParent(incomingParent, children.Where(n => !IsContractChild(n)).ToList(), children.Where(IsContractChild).ToList());
        }
    }
}
//=====================================================================================\
// Fork Change Notes
//-------------------------------------------------------------------------------------/
// 2026-12-09 - R4-89 (r4): new file. The server takes a goal an active contract's game met or failed for good, and keeps
//   it so when a game's whole ContractSystem still has it open.
// 2026-12-10 - R4-112 (r4): goal lists of different length. A survey point that bounces is met and stock adds a goal for
//   the next point; the server refused the longer list and kept the point open (bouncesLeft 3), so a rejoin opened it
//   again and meeting it again paid again. A received contract whose goal list extends the stored one is stored
//   (TakeFinalGoals returns the node to store); a whole ContractSystem never shrinks a stored list (KeepFinalGoals
//   returns true and the stored contract replaces the game's copy).
// 2026-12-15 - R4-344 (r4): goals that count up while they stay open. A deployed-science contract's goal adds each station
//   send to scienceCollected; the count changed only in the game that saw the send, the final-goal rule never took it,
//   the contract-lock holder's ContractSystem (count 0 there) kept the server at 0, and a rejoin loaded 0 again (10 %
//   lost in a test). KeepLargerCounters keeps the larger count on both paths: a contract a game sends (LmpClient sends
//   it when the count grows) and a whole ContractSystem.
//-------------------------------------------------------------------------------------/
