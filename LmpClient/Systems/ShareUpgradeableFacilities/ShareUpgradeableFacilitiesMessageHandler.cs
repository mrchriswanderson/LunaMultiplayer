using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Systems.ShareCareer;
using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Upgradeables;

namespace LmpClient.Systems.ShareUpgradeableFacilities
{
    public class ShareUpgradeableFacilitiesMessageHandler : SubSystem<ShareUpgradeableFacilitiesSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is ShareProgressBaseMsgData msgData)) return;
            if (msgData.ShareProgressMessageType != ShareProgressMessageType.FacilityUpgrade) return;

            if (msgData is ShareProgressFacilityUpgradeMsgData data)
            {
                var facilityId = data.FacilityId;
                var level = data.Level;
                var normLevel = data.NormLevel; // FORK: lmp-cs43 (4b)
                LunaLog.Log("Queue FacilityLevelUpdate.");
                ShareCareerSystem.Singleton.QueueAction(() =>
                {
                    FacilityLevelUpdate(facilityId, level, normLevel);
                });
            }
        }

        private static void FacilityLevelUpdate(string facilityId, int newLevel, float normLevel)
        {
            System.StartIgnoringEvents();

            var facility = Object.FindObjectsOfType<UpgradeableFacility>().FirstOrDefault(o => o.id == facilityId);
            if (facility != null)
            {
                facility.SetLevel(newLevel);
            }
            else
            {
                // FORK: lmp-cs43 (4b) -- no building loaded here (flight, editor, tracking station): keep the level
                StoreLevel(facilityId, normLevel);
            }

            //Listen to the events again.
            System.StopIgnoringEvents();
        }

        // FORK: lmp-cs43 (4b) -- the game's facilities scenario keeps the level of a building that is not loaded; the
        // Space Center reads it when it loads, and the crew cap, part and science limits read it meanwhile
        private static void StoreLevel(string facilityId, float normLevel)
        {
            var protos = ScenarioUpgradeableFacilities.protoUpgradeables;
            if (protos == null || !protos.TryGetValue(facilityId, out var proto) || proto == null)
            {
                LunaLog.LogWarning($"[LMP]: lmp-cs43 facility {facilityId} level {normLevel}: not in this game's facilities scenario, not kept");
                return;
            }
            if (proto.configNode == null) proto.configNode = new ConfigNode();
            proto.configNode.SetValue("lvl", normLevel.ToString(CultureInfo.InvariantCulture), true);
            LunaLog.Log($"[LMP]: lmp-cs43 facility {facilityId} level {normLevel} kept (the building is not loaded in this scene)");
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-12 - lmp-cs43 (4b): a building upgrade from another game is kept everywhere.
//   The level was applied only to buildings loaded in the scene, so a game in flight,
//   the editor or the tracking station dropped it and disagreed with the server until
//   it rejoined (an upgrade it then made lowered the level for everyone). The level is
//   now kept in the game's facilities scenario when the building is not loaded.
//   Tested: (pending) one game upgrades while another flies; the flyer, back at the
//   Space Center, shows the new level without a rejoin.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
