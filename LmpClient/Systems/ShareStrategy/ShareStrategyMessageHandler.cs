using KSP.UI.Screens;
using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Extensions;
using LmpClient.Systems.ShareFunds;
using LmpClient.Systems.ShareReputation;
using LmpClient.Systems.ShareScience;
using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;
using Strategies;
using System;
using System.Collections.Concurrent;
using System.Globalization;

namespace LmpClient.Systems.ShareStrategy
{
    public class ShareStrategyMessageHandler : SubSystem<ShareStrategySystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is ShareProgressBaseMsgData msgData)) return;
            if (msgData.ShareProgressMessageType != ShareProgressMessageType.StrategyUpdate) return;

            if (msgData is ShareProgressStrategyMsgData data)
            {
                var strategy = new StrategyInfo(data.Strategy); //create a copy of the strategyInfo object so it will not change in the future.
                LunaLog.Log($"Queue StrategyUpdate with: {strategy.Name}");
                System.QueueAction(() =>
                {
                    StrategyUpdate(strategy);
                });
            }
        }

        private static void StrategyUpdate(StrategyInfo strategyInfo)
        {
            var incomingStrategyNode = ConvertByteArrayToConfigNode(strategyInfo.Data, strategyInfo.NumBytes);
            if (incomingStrategyNode == null) return;
            var incomingStrategyFactor = float.Parse(incomingStrategyNode.GetValue("factor"), CultureInfo.InvariantCulture);
            var incomingStrategyIsActive = bool.Parse(incomingStrategyNode.GetValue("isActive"));

            //Don't listen to these events for the time this message is processing.
            System.StartIgnoringEvents();
            ShareFundsSystem.Singleton.StartIgnoringEvents();
            ShareScienceSystem.Singleton.StartIgnoringEvents();
            ShareReputationSystem.Singleton.StartIgnoringEvents();

            var strategyIndex = StrategySystem.Instance.Strategies.FindIndex(s => s.Config.Name == strategyInfo.Name);
            if (strategyIndex != -1)
            {
                if (incomingStrategyIsActive)
                {
                    // FORK: lmp-cs15 (20) -- N43: stock Activate() returns false at CanBeActivated (the Administration
                    // building's limits, the costs) in a game that did not choose the strategy, and upstream logged
                    // "activated" anyway: the effect never ran there. The activating game has passed the checks and paid;
                    // here the strategy is only set active and its effects registered (no checks, no charge).
                    StrategySystem.Instance.Strategies[strategyIndex].Factor = incomingStrategyFactor;
                    ApplyReceivedState(StrategySystem.Instance.Strategies[strategyIndex], true, incomingStrategyNode, strategyInfo.Name, incomingStrategyFactor);
                }
                else
                {
                    // FORK: lmp-cs15 (20) -- N43: the same for a received end (stock Deactivate checks CanBeDeactivated)
                    StrategySystem.Instance.Strategies[strategyIndex].Factor = incomingStrategyFactor;
                    ApplyReceivedState(StrategySystem.Instance.Strategies[strategyIndex], false, incomingStrategyNode, strategyInfo.Name, incomingStrategyFactor);
                }
            }

            if (Administration.Instance) Administration.Instance.RedrawPanels();

            //Listen to the events again. Restore funds, science and reputation in case the contract action changed some of that.
            ShareFundsSystem.Singleton.StopIgnoringEvents(true);
            ShareScienceSystem.Singleton.StopIgnoringEvents(true);
            ShareReputationSystem.Singleton.StopIgnoringEvents(true);
            GameEvents.Contract.onContractsListChanged.Fire();
            System.StopIgnoringEvents();
        }

        // FORK: lmp-cs15 (20) -- N43: a received strategy's state applied as the activating (or ending) game
        // already decided it: isActive, the date, and the effects registered or unregistered, without stock's
        // CanBeActivated / CanBeDeactivated checks or its setup charge. The log says what was really done.
        private static void ApplyReceivedState(Strategy strategy, bool active, ConfigNode node, string name, float factor)
        {
            if (strategy.IsActive == active)
            {
                LunaLog.Log($"StrategyUpdate received - {name} already {(active ? "active" : "inactive")} here (factor {factor})");
                return;
            }
            try
            {
                var t = HarmonyLib.Traverse.Create(strategy);
                var now = Planetarium.GetUniversalTime();
                if (active)
                {
                    var date = now;
                    if (node.HasValue("date")) double.TryParse(node.GetValue("date"), NumberStyles.Float, CultureInfo.InvariantCulture, out date);
                    t.Field("isActive").SetValue(true);
                    t.Field("dateActivated").SetValue(date);
                    t.Method("Register").GetValue();
                }
                else
                {
                    t.Method("Unregister").GetValue();
                    t.Field("isActive").SetValue(false);
                }
                LunaLog.Log($"StrategyUpdate received - strategy {(active ? "activated" : "deactivated")}: {name} - with factor: {factor} (applied as received; IsActive now {strategy.IsActive})");
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: StrategyUpdate received - {name} not {(active ? "activated" : "deactivated")}: {e.Message}");
            }
        }

        /// <summary>
        /// Convert a byte array to a ConfigNode.
        /// If anything goes wrong it will return null.
        /// </summary>
        private static ConfigNode ConvertByteArrayToConfigNode(byte[] data, int numBytes)
        {
            ConfigNode node;
            try
            {
                node = data.DeserializeToConfigNode(numBytes);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Error while deserializing strategy configNode: {e}");
                return null;
            }

            if (node == null)
            {
                LunaLog.LogError("[LMP]: Error, the strategy configNode was null.");
                return null;
            }

            if (!node.HasValue("isActive"))
            {
                LunaLog.LogError("[LMP]: Error, the strategy configNode is invalid (isActive missing).");
                return null;
            }

            return node;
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
// 2026-12-07 - lmp-cs15 (20): a received strategy takes effect (N43).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs15-coop-career-contracts-science.md
//   r3 Test 6 ST1 on 8802: Player2 activated Fundraising Campaign (5%); Player1's and the
//   master's games logged "strategy activated" but stock Strategy.Activate() had returned
//   false at CanBeActivated (no local StrategySetup charge), so its effect never ran: the
//   contract's +8 reputation and a world first's +2 came in whole, not 5% converted to
//   funds. Now a received activation or end sets isActive (and the activation date) and
//   registers or unregisters the effects directly, without the checks or the charge the
//   activating game already passed and paid; the log line says what was really done.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
