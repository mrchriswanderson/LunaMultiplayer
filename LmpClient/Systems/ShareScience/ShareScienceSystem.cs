using System;
using LmpClient.Events;
using LmpClient.Systems.ShareProgress;
using LmpCommon.Enums;

namespace LmpClient.Systems.ShareScience
{
    public class ShareScienceSystem : ShareProgressBaseSystem<ShareScienceSystem, ShareScienceMessageSender, ShareScienceMessageHandler>
    {
        // FORK: lmp-cs15 (6) -- the last science this game knew (P3)
        public float? LastKnownScience { get; set; }

        public override string SystemName { get; } = nameof(ShareScienceSystem);

        private ShareScienceEvents ShareScienceEvents { get; } = new ShareScienceEvents();

        private float _lastScience;

        protected override bool ShareSystemReady => ResearchAndDevelopment.Instance != null;

        protected override GameMode RelevantGameModes => GameMode.Career | GameMode.Science;

        public bool Reverting { get; set; }

        protected override void OnEnabled()
        {
            base.OnEnabled();

            if (!CurrentGameModeIsRelevant) return;
            GameEvents.OnScienceChanged.Add(ShareScienceEvents.ScienceChanged);

            RevertEvent.onRevertingToLaunch.Add(ShareScienceEvents.RevertingDetected);
            RevertEvent.onReturningToEditor.Add(ShareScienceEvents.RevertingToEditorDetected);
            GameEvents.onLevelWasLoadedGUIReady.Add(ShareScienceEvents.LevelLoaded);
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            LastKnownScience = null; // FORK: lmp-cs15 (6)

            //Always try to remove the event, as when we disconnect from a server the server settings will get the default values
            GameEvents.OnScienceChanged.Remove(ShareScienceEvents.ScienceChanged);

            RevertEvent.onRevertingToLaunch.Remove(ShareScienceEvents.RevertingDetected);
            RevertEvent.onReturningToEditor.Remove(ShareScienceEvents.RevertingToEditorDetected);
            GameEvents.onLevelWasLoadedGUIReady.Remove(ShareScienceEvents.LevelLoaded);

            Reverting = false;
            _lastScience = 0;
        }

        public override void SaveState()
        {
            base.SaveState();
            _lastScience = ResearchAndDevelopment.Instance.Science;
        }

        public override void RestoreState()
        {
            base.RestoreState();
            // FORK: lmp-cs15 (10) -- say when a received change's local effect is put back
            // FORK: R4-36 (r4) -- put back only when it changed: an unchanged value was set again at every received
            // achievement, and the game logged a "reason: None" change each time
            if (Math.Abs(ResearchAndDevelopment.Instance.Science - _lastScience) <= 1e-6) return;
            LunaLog.Log($"Science put back to {_lastScience} (was {ResearchAndDevelopment.Instance.Science}) after changes LMP did not share (a received contract change, a revert)");
            ResearchAndDevelopment.Instance.SetScience(_lastScience, TransactionReasons.None);
        }

        public void SetScienceWithoutTriggeringEvent(float science)
        {
            if (!CurrentGameModeIsRelevant) return;

            StartIgnoringEvents();
            ResearchAndDevelopment.Instance.SetScience(science, TransactionReasons.None);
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
// 2026-12-07 - lmp-cs15 (6): LastKnownScience, the base of the next science change (P3).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs15-coop-career-contracts-science.md
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs15 (10): a log line when the science put back after a received
//   contract change differs from the game's (finding N17, r3's C4 on 8802: the master's
//   game paid a received contract's advance locally and LMP set it back with no line).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs15-coop-career-contracts-science.md
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
