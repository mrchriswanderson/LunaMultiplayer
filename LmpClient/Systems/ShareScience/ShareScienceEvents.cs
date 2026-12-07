using LmpClient.Base;

namespace LmpClient.Systems.ShareScience
{
    public class ShareScienceEvents : SubSystem<ShareScienceSystem>
    {
        public void ScienceChanged(float science, TransactionReasons reason)
        {
            // FORK: lmp-cs15 (6) -- the change from the last science known, kept even while events are ignored (P3)
            var change = System.LastKnownScience.HasValue ? science - System.LastKnownScience.Value : double.NaN;
            System.LastKnownScience = science;
            if (System.IgnoreEvents) return;

            System.MessageSender.SendScienceMessage(science, reason.ToString(), change); // FORK: lmp-cs15 (6)
        }

        public void RevertingDetected()
        {
            System.Reverting = true;
            System.StartIgnoringEvents();
        }

        public void RevertingToEditorDetected(EditorFacility data)
        {
            System.Reverting = true;
            System.StartIgnoringEvents();
        }

        public void LevelLoaded(GameScenes data)
        {
            // FORK: lmp-cs15 (6) -- a scene load can change it without an event: the base set again
            System.LastKnownScience = ResearchAndDevelopment.Instance != null ? ResearchAndDevelopment.Instance.Science : (float?)null;
            if (System.Reverting)
            {
                System.Reverting = false;
                System.StopIgnoringEvents(true);
            }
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
// 2026-12-07 - lmp-cs15 (6): the science sent with its change (P3).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs15-coop-career-contracts-science.md
//   The change is the new value less LastKnownScience (kept even while events are ignored;
//   set again at each scene load, as upstream does for funds).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
