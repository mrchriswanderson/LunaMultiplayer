using HarmonyLib;
using KSP.UI.Screens;
using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Systems.ShareCareer;
using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace LmpClient.Systems.ShareExperimentalParts
{
    public class ShareExperimentalPartsMessageHandler : SubSystem<ShareExperimentalPartsSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is ShareProgressBaseMsgData msgData)) return;
            if (msgData.ShareProgressMessageType != ShareProgressMessageType.ExperimentalPart) return;

            if (msgData is ShareProgressExperimentalPartMsgData data)
            {
                // FORK: R4-49 (r4) -- a missing name is skipped (string.Copy throws on null)
                if (string.IsNullOrEmpty(data.PartName)) return;

                var partName = string.Copy(data.PartName);
                var count = data.Count;
                LunaLog.Log($"Queue ExperimentalPart: part {partName} count {count}");
                ShareCareerSystem.Singleton.QueueAction(() => ExperimentalPart(partName, count));
            }
        }

        // FORK: R4-49 (r4) -- QueueAction runs the action at once when it can, inside the message handler, and any throw
        // there drops the connection ("Error handling message type ..."). Each step is guarded on its own, and events
        // are always switched back on (before, a throw left them ignored).
        private static void ExperimentalPart(string partName, int count)
        {
            System.StartIgnoringEvents();
            try
            {
                try
                {
                    var partInfo = PartLoader.getPartInfoByName(partName);
                    var currentExperimentalParts = ResearchAndDevelopment.Instance == null ? null :
                        Traverse.Create(ResearchAndDevelopment.Instance).Field<Dictionary<AvailablePart, int>>("experimentalPartsStock").Value;

                    if (partInfo == null)
                        LunaLog.LogWarning($"Experimental part {partName} is not loaded in this game: skipped");
                    else if (currentExperimentalParts == null)
                        LunaLog.LogWarning($"Experimental part {partName}: no R&D table in this scene: skipped");
                    else
                    {
                        //Silently add/remove experimental parts without triggering the event
                        if (currentExperimentalParts.TryGetValue(partInfo, out var currentCount))
                        {
                            if (count == 0)
                                currentExperimentalParts.Remove(partInfo);
                            else if (currentCount != count)
                                currentExperimentalParts[partInfo] = count;
                        }
                        else if (count > 0)
                            currentExperimentalParts.Add(partInfo, count);
                    }
                }
                catch (Exception e)
                {
                    LunaLog.LogError($"Experimental part {partName} count {count}: could not update the R&D table: {e}");
                }

                //Refresh RD nodes in case we are in the RD screen
                try
                {
                    if (RDController.Instance && RDController.Instance.partList)
                    {
                        RDController.Instance.partList.Refresh();
                        RDController.Instance.UpdatePanel();
                    }
                }
                catch (Exception e)
                {
                    LunaLog.LogError($"Experimental part {partName}: R&D screen refresh failed: {e}");
                }

                //Refresh the part list in case we are in the VAB/SPH
                try
                {
                    if (EditorPartList.Instance) EditorPartList.Instance.Refresh();
                }
                catch (Exception e)
                {
                    LunaLog.LogError($"Experimental part {partName}: editor part list refresh failed: {e}");
                }
            }
            finally
            {
                System.StopIgnoringEvents();
            }

            LunaLog.Log($"Experimental part received part: {partName} count {count}");
        }
    }
}
