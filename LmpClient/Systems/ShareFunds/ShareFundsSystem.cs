using LmpClient.Events;
using LmpClient.Systems.ShareProgress;
using LmpCommon.Enums;
using System;
using Guid = System.Guid;

namespace LmpClient.Systems.ShareFunds
{
    public class ShareFundsSystem : ShareProgressBaseSystem<ShareFundsSystem, ShareFundsMessageSender, ShareFundsMessageHandler>
    {
        public override string SystemName { get; } = nameof(ShareFundsSystem);

        private ShareFundsEvents ShareFundsEvents { get; } = new ShareFundsEvents();

        private double _lastFunds;

        //This queue system is not used because we use one big queue in ShareCareerSystem for this system.
        protected override bool ShareSystemReady => true;

        protected override GameMode RelevantGameModes => GameMode.Career;

        public bool Reverting { get; set; }

        public Tuple<Guid, float> CurrentShipCost { get; set; }

        /// <summary>
        /// Last <see cref="Funding.Funds"/> value we observed via <see cref="GameEvents.OnFundsChanged"/>.
        /// Used to compute the delta of a subsequent funds-change event so that when KSP fires a
        /// <see cref="TransactionReasons.VesselRollout"/> (the launch charge), we can record the exact
        /// amount debited and refund it on revert-to-editor. We cannot derive the launch cost from
        /// <c>ShipConstruction.AssembleForLaunch</c> because KSP debits the funds *before* that method
        /// runs (the save-for-revert snapshot is taken in between), so any pre/post measurement around
        /// <c>AssembleForLaunch</c> sees zero delta.
        /// </summary>
        public double? LastKnownFunds { get; set; }

        protected override void OnEnabled()
        {
            base.OnEnabled();

            if (!CurrentGameModeIsRelevant) return;
            GameEvents.OnFundsChanged.Add(ShareFundsEvents.FundsChanged);

            RevertEvent.onRevertingToLaunch.Add(ShareFundsEvents.RevertingDetected);
            RevertEvent.onReturningToEditor.Add(ShareFundsEvents.RevertingToEditorDetected);
            GameEvents.onLevelWasLoadedGUIReady.Add(ShareFundsEvents.LevelLoaded);
            GameEvents.onVesselSwitching.Add(ShareFundsEvents.VesselSwitching);
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();

            //Always try to remove the event, as when we disconnect from a server the server settings will get the default values
            GameEvents.OnFundsChanged.Remove(ShareFundsEvents.FundsChanged);

            RevertEvent.onRevertingToLaunch.Remove(ShareFundsEvents.RevertingDetected);
            RevertEvent.onReturningToEditor.Remove(ShareFundsEvents.RevertingToEditorDetected);
            GameEvents.onLevelWasLoadedGUIReady.Remove(ShareFundsEvents.LevelLoaded);
            GameEvents.onVesselSwitching.Remove(ShareFundsEvents.VesselSwitching);

            _lastFunds = 0;
            Reverting = false;
            CurrentShipCost = null;
            LastKnownFunds = null;
        }

        public override void SaveState()
        {
            base.SaveState();
            _lastFunds = Funding.Instance.Funds;
        }

        public override void RestoreState()
        {
            base.RestoreState();
            // FORK: lmp-cs15 (10) -- say when a received change's local effect is put back
            // FORK: R4-36 (r4) -- put back only when it changed: an unchanged value was set again at every received
            // achievement, and the game logged a "reason: None" change each time
            if (Math.Abs(Funding.Instance.Funds - _lastFunds) <= 1e-6) return;
            LunaLog.Log($"Funds put back to {_lastFunds} (was {Funding.Instance.Funds}) after changes LMP did not share (a received contract change, a revert)");
            Funding.Instance.SetFunds(_lastFunds, TransactionReasons.None);
        }

        public void SetFundsWithoutTriggeringEvent(double funds)
        {
            if (!CurrentGameModeIsRelevant) return;

            StartIgnoringEvents();
            Funding.Instance.SetFunds(funds, TransactionReasons.None);
            StopIgnoringEvents();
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
// 2026-12-07 - lmp-cs15 (10): a log line when the funds put back after a received
//   contract change differs from the game's (finding N17, r3's C4 on 8802: the master's
//   game paid a received contract's advance locally and LMP set it back with no line).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs15-coop-career-contracts-science.md
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
