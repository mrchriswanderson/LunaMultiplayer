using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Extensions;
using LmpClient.Systems.ShareFunds;
using LmpClient.Systems.ShareReputation;
using LmpClient.Systems.ShareScience;
using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;
using System;
using System.Collections.Concurrent;

namespace LmpClient.Systems.ShareAchievements
{
    public class ShareAchievementsMessageHandler : SubSystem<ShareAchievementsSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is ShareProgressBaseMsgData msgData)) return;
            if (msgData.ShareProgressMessageType != ShareProgressMessageType.AchievementsUpdate) return;

            if (msgData is ShareProgressAchievementsMsgData data)
            {
                var incomingAchievement = ConvertByteArrayToAchievement(data.Data, data.NumBytes, data.Id);

                var incomingNode = SafeConfigNode(data.Data, data.NumBytes); // FORK: lmp-cs15 (12)
                LunaLog.Log("Queue AchievementsUpdate");
                System.QueueAction(() =>
                {
                    AchievementUpdate(incomingAchievement, incomingNode);
                });
            }
        }


        private static void AchievementUpdate(ProgressNode incomingAchievement, ConfigNode incomingNode)
        {
            if (incomingAchievement == null) return;

            System.StartIgnoringEvents();
            ShareFundsSystem.Singleton.StartIgnoringEvents();
            ShareScienceSystem.Singleton.StartIgnoringEvents();
            ShareReputationSystem.Singleton.StartIgnoringEvents();

            var achievementIndex = -1;
            for (var i = 0; i < ProgressTracking.Instance.achievementTree.Count; i++)
            {
                if (ProgressTracking.Instance.achievementTree[i].Id != incomingAchievement.Id) continue;
                achievementIndex = i;
                break;
            }

            if (achievementIndex != -1)
            {
                //found the same achievement in the achievementTree
                if (!ProgressTracking.Instance.achievementTree[achievementIndex].IsReached && incomingAchievement.IsReached)
                    ProgressTracking.Instance.achievementTree[achievementIndex].Reach();

                if (!ProgressTracking.Instance.achievementTree[achievementIndex].IsComplete && incomingAchievement.IsComplete)
                    ProgressTracking.Instance.achievementTree[achievementIndex].Complete();

                // FORK: lmp-cs15 (12) -- the node's children too (a body's SurfaceEVA, Science, Landing ...): only the
                //   top node was marked, so a game that had not seen them reached them again and was paid again (N22)
                MergeChildren(ProgressTracking.Instance.achievementTree[achievementIndex], incomingNode, incomingAchievement.Id);

                LunaLog.Log($"Achievement was updated: {incomingAchievement.Id}");
            }
            else
            {
                //didn't found the same achievement in the achievmentTree
                ProgressTracking.Instance.achievementTree.AddNode(incomingAchievement);
                LunaLog.Log($"Achievement was added: {incomingAchievement.Id}");
            }


            //Listen to the events again.
            //Restore funds, science and reputation in case the achievement action changed some of that.
            ShareFundsSystem.Singleton.StopIgnoringEvents(true);
            ShareScienceSystem.Singleton.StopIgnoringEvents(true);
            ShareReputationSystem.Singleton.StopIgnoringEvents(true);
            System.StopIgnoringEvents();
        }

        // FORK: lmp-cs15 (12) -- the received ConfigNode, kept to merge the node's children
        private static ConfigNode SafeConfigNode(byte[] data, int numBytes)
        {
            try { return data.DeserializeToConfigNode(numBytes); }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// FORK: lmp-cs15 (12) -- each child of the local node that the received one has reached or completed, and the
        /// local one has not, takes the received state (ProgressNode.Load: no events, no rewards; the reward was paid
        /// once, in the game that reached it, and shared as funds). A child the local game has further is left alone.
        /// </summary>
        private static void MergeChildren(ProgressNode local, ConfigNode incoming, string path)
        {
            if (local?.Subtree == null || incoming == null) return;
            for (var i = 0; i < local.Subtree.Count; i++)
            {
                var child = local.Subtree[i];
                if (child == null || !incoming.HasNode(child.Id)) continue;
                var childNode = incoming.GetNode(child.Id);
                var inReached = childNode.HasValue("reached");
                var inComplete = childNode.HasValue("completed") || childNode.HasValue("completedManned") || childNode.HasValue("completedUnmanned");
                if ((inComplete && !child.IsComplete) || (inReached && !child.IsReached && !child.IsComplete))
                {
                    try
                    {
                        child.Load(childNode);
                        LunaLog.Log($"Achievement was updated: {path}/{child.Id} ({(inComplete ? "complete" : "reached")}, from another game)");
                    }
                    catch (Exception e) { LunaLog.LogError($"[LMP]: Error while merging achievement {path}/{child.Id}: {e.Message}"); }
                }
                MergeChildren(child, childNode, path + "/" + child.Id);
            }
        }

        /// <summary>
        /// Convert a byte array to a ConfigNode and then to a ProgressNode.
        /// If anything goes wrong it will return null.
        /// </summary>
        /// <param name="data">The byte array that represents the configNode</param>
        /// <param name="numBytes">The length of the byte array</param>
        /// <param name="progressNodeId">The Id of the ProgressNode</param>
        /// <returns></returns>
        private static ProgressNode ConvertByteArrayToAchievement(byte[] data, int numBytes, string progressNodeId)
        {
            ConfigNode node;
            try
            {
                node = data.DeserializeToConfigNode(numBytes);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Error while deserializing achievement configNode: {e}");
                return null;
            }

            if (node == null)
            {
                LunaLog.LogError("[LMP]: Error, the achievement configNode was null.");
                return null;
            }

            ProgressNode achievement;
            try
            {
                achievement = new ProgressNode(progressNodeId, false);
                achievement.Load(node);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Error while deserializing achievement: {e}");
                return null;
            }

            return achievement;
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
// 2026-12-07 - lmp-cs15 (12): a received achievement's children are applied (N22).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs15-coop-career-contracts-science.md
//   A world first is shared as its body's node ("Kerbin"); AchievementUpdate only called
//   Reach()/Complete() on that top node, so its children (SurfaceEVA, Science, Landing
//   ...) stayed unreached in the other games, and each game that reached one again was
//   paid again (r3 Test 2 on 8802: Player2 was paid SurfaceEVA and Science, 3200 funds
//   and 1 rep each, after Player1). Now each child the received node has reached or
//   completed is loaded into the local tree (no events, no reward).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
