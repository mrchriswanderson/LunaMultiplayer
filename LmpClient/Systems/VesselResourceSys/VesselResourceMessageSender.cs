using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpClient.Systems.TimeSync;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using System.Collections.Generic;

namespace LmpClient.Systems.VesselResourceSys
{
    public class VesselResourceMessageSender : SubSystem<VesselResourceSystem>, IMessageSender
    {
        private static readonly List<VesselResourceInfo> Resources = new List<VesselResourceInfo>();

        public void SendMessage(IMessageData msg)
        {
            NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<VesselCliMsg>(msg));
        }

        public void SendVesselResources(Vessel vessel)
        {
            var resourceCount = 0;

            var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<VesselResourceMsgData>();
            msgData.GameTime = TimeSyncSystem.UniversalTime;
            msgData.VesselId = vessel.id;

            for (var i = 0; i < vessel.protoVessel.protoPartSnapshots.Count; i++)
            {
                if (vessel.protoVessel.protoPartSnapshots[i]?.resources == null) continue;

                // FORK: R4-22 (r4) -- just after a rollout the craft's part snapshots can still carry flight id 0, and every
                // other game logged a pair of "Skipping ProtoPart resource write ... part 0" warnings: the live part's id is
                // used then, and a part with no id yet is left out of this message (the next one, 2.5 s later, has it)
                var partFlightId = vessel.protoVessel.protoPartSnapshots[i].flightID;
                if (partFlightId == 0 && vessel.protoVessel.protoPartSnapshots[i].partRef != null)
                    partFlightId = vessel.protoVessel.protoPartSnapshots[i].partRef.flightID;
                if (partFlightId == 0) continue;

                for (var j = 0; j < vessel.protoVessel.protoPartSnapshots[i].resources.Count; j++)
                {
                    var resource = vessel.protoVessel.protoPartSnapshots[i].resources[j]?.resourceRef;
                    if (resource == null) continue;

                    if (Resources.Count > resourceCount)
                    {
                        Resources[resourceCount].ResourceName = resource.resourceName;
                        Resources[resourceCount].PartFlightId = partFlightId;
                        Resources[resourceCount].Amount = resource.amount;
                        Resources[resourceCount].FlowState = resource.flowState;
                    }
                    else
                    {
                        Resources.Add(new VesselResourceInfo
                        {
                            ResourceName = resource.resourceName,
                            PartFlightId = partFlightId,
                            Amount = resource.amount,
                            FlowState = resource.flowState
                        });
                    }

                    resourceCount++;
                }
            }

            msgData.ResourcesCount = resourceCount;

            if (msgData.Resources.Length < resourceCount)
            {
                msgData.Resources = new VesselResourceInfo[resourceCount];
            }

            for (var i = 0; i < resourceCount; i++)
            {
                if (msgData.Resources[i] == null)
                    msgData.Resources[i] = new VesselResourceInfo(Resources[i]);
                else
                    msgData.Resources[i].CopyFrom(Resources[i]);
            }

            SendMessage(msgData);
        }
    }
}
