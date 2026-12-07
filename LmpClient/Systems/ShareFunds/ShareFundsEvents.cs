using LmpClient.Base;
using System;

namespace LmpClient.Systems.ShareFunds
{
    public class ShareFundsEvents : SubSystem<ShareFundsSystem>
    {
        public void FundsChanged(double funds, TransactionReasons reason)
        {
            // FORK: lmp-cs15 (5) -- the change, from the last funds this game knew (P3)
            var change = System.LastKnownFunds.HasValue ? funds - System.LastKnownFunds.Value : double.NaN;
            //Capture rollout debit here so revert-to-editor can refund the exact launch cost.
            //Always update LastKnownFunds, even when events are ignored, to keep deltas correct.
            if (System.LastKnownFunds.HasValue)
            {
                var delta = System.LastKnownFunds.Value - funds;
                if (reason == TransactionReasons.VesselRollout && delta > 0)
                {
                    System.CurrentShipCost = new Tuple<Guid, float>(Guid.Empty, (float)delta);
                }
            }
            System.LastKnownFunds = funds;
            LunaLog.Log($"Funds changed to: {funds} reason: {reason}");
            
            if (System.IgnoreEvents) return;
            System.MessageSender.SendFundsMessage(funds, reason.ToString(), change); // FORK: lmp-cs15 (5)
        }

        public void RevertingDetected()
        {
            System.Reverting = true;
            System.StartIgnoringEvents();
        }

        public void RevertingToEditorDetected(EditorFacility data)
        {
            System.Reverting = true;

            if (System.CurrentShipCost != null)
            {
                Funding.Instance.AddFunds(System.CurrentShipCost.Item2, TransactionReasons.VesselRecovery);
                System.CurrentShipCost = null;
            }
            System.StartIgnoringEvents();
        }

        public void LevelLoaded(GameScenes data)
        {
            //Re-seed tracker because scene loads can change funds without firing OnFundsChanged.
            if (Funding.Instance != null)
                System.LastKnownFunds = Funding.Instance.Funds;

            if (System.Reverting)
            {
                System.Reverting = false;
                System.StopIgnoringEvents(true);
            }
        }

        public void VesselSwitching(Vessel data0, Vessel data1)
        {
            //Keep pending launch refund during revert flows; clear it on normal vessel switches.
            if (System.Reverting) return;
            System.CurrentShipCost = null;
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
// 2026-12-07 - lmp-cs15 (5): the funds sent with their change (P3).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs15-coop-career-contracts-science.md
//   The change is the new funds less LastKnownFunds (kept even while events are ignored,
//   so a value set from the server is the base of the next change).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
