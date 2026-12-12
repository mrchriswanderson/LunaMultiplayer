using LmpClient.Events;
using LmpClient.Extensions;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;
using System;
using UnityEngine;

namespace LmpClient.Systems.VesselPartSyncFieldSys
{
    /// <summary>
    /// Class that maps a message class to a system class. This way we avoid the message caching issues
    /// </summary>
    public class VesselPartSyncField
    {
        #region Fields and Properties

        public double GameTime;
        public Guid VesselId;

        public uint PartFlightId;
        public string ModuleName;
        public string FieldName;

        public PartSyncFieldType FieldType;

        public string StrValue;
        public bool BoolValue;
        public short ShortValue;
        public ushort UShortValue;
        public int IntValue;
        public uint UIntValue;
        public float FloatValue;
        public long LongValue;
        public ulong ULongValue;
        public double DoubleValue;
        public Vector2 Vector2Value;
        public Vector3 Vector3Value;
        public Quaternion QuaternionValue;

        #endregion

        public void ProcessPartFieldSync()
        {
            var vessel = FlightGlobals.FindVessel(VesselId);
            if (vessel == null) return;

            if (!VesselCommon.DoVesselChecks(VesselId))
                return;

            var part = vessel.protoVessel.GetProtoPart(PartFlightId);
            var module = part?.FindProtoPartModuleInProtoPart(ModuleName);
            if (module != null)
            {
                switch (FieldType)
                {
                    case PartSyncFieldType.Boolean:
                        module.moduleValues.SetValue(FieldName, BoolValue);
                        PartModuleEvent.onPartModuleBoolFieldProcessed.Fire(module, FieldName, BoolValue);
                        break;
                    case PartSyncFieldType.Short:
                        module.moduleValues.SetValue(FieldName, ShortValue);
                        PartModuleEvent.onPartModuleShortFieldProcessed.Fire(module, FieldName, ShortValue);
                        break;
                    case PartSyncFieldType.UShort:
                        module.moduleValues.SetValue(FieldName, UShortValue);
                        PartModuleEvent.onPartModuleUShortFieldProcessed.Fire(module, FieldName, UShortValue);
                        break;
                    case PartSyncFieldType.Integer:
                        module.moduleValues.SetValue(FieldName, IntValue);
                        PartModuleEvent.onPartModuleIntFieldProcessed.Fire(module, FieldName, IntValue);
                        break;
                    case PartSyncFieldType.UInteger:
                        module.moduleValues.SetValue(FieldName, UIntValue);
                        PartModuleEvent.onPartModuleUIntFieldProcessed.Fire(module, FieldName, UIntValue);
                        break;
                    case PartSyncFieldType.Float:
                        module.moduleValues.SetValue(FieldName, FloatValue);
                        PartModuleEvent.onPartModuleFloatFieldProcessed.Fire(module, FieldName, FloatValue);
                        break;
                    case PartSyncFieldType.Long:
                        module.moduleValues.SetValue(FieldName, LongValue);
                        PartModuleEvent.onPartModuleLongFieldProcessed.Fire(module, FieldName, LongValue);
                        break;
                    case PartSyncFieldType.ULong:
                        module.moduleValues.SetValue(FieldName, ULongValue);
                        PartModuleEvent.onPartModuleULongFieldProcessed.Fire(module, FieldName, ULongValue);
                        break;
                    case PartSyncFieldType.Double:
                        module.moduleValues.SetValue(FieldName, DoubleValue);
                        PartModuleEvent.onPartModuleDoubleFieldProcessed.Fire(module, FieldName, DoubleValue);
                        break;
                    case PartSyncFieldType.Vector2:
                        module.moduleValues.SetValue(FieldName, Vector2Value);
                        PartModuleEvent.onPartModuleVector2FieldProcessed.Fire(module, FieldName, Vector2Value);
                        break;
                    case PartSyncFieldType.Vector3:
                        module.moduleValues.SetValue(FieldName, Vector3Value);
                        PartModuleEvent.onPartModuleVector3FieldProcessed.Fire(module, FieldName, Vector3Value);
                        break;
                    case PartSyncFieldType.Quaternion:
                        module.moduleValues.SetValue(FieldName, QuaternionValue);
                        PartModuleEvent.onPartModuleQuaternionFieldProcessed.Fire(module, FieldName, QuaternionValue);
                        break;
                    case PartSyncFieldType.String:
                        module.moduleValues.SetValue(FieldName, StrValue);
                        PartModuleEvent.onPartModuleStringFieldProcessed.Fire(module, FieldName, StrValue);
                        break;
                    case PartSyncFieldType.Enum:
                        module.moduleValues.SetValue(FieldName, StrValue);
                        PartModuleEvent.onPartModuleEnumFieldProcessed.Fire(module, FieldName, IntValue, StrValue);
                        // FORK: lmp-cs43 (1) -- and to the part on screen (a parachute opened by the owner opens here too)
                        if (vessel.loaded) LivePartState.ApplyEnum(module, FieldName, StrValue);
                        break;
                    case PartSyncFieldType.Object:
                        module.moduleValues.SetValue(FieldName, StrValue);
                        PartModuleEvent.onPartModuleObjectFieldProcessed.Fire(module, FieldName, StrValue);
                        //We do not set the value of objects in the module as we cannot be sure if they can be transformed from a string back to the object
                        break;
                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-12 - lmp-cs43 (1): a received part state reaches the part on screen.
//   A field change from the craft's owner was written only to the saved copy, so a
//   parachute opened by staging, an action group or a program stayed packed in every
//   other game. An enum field is now also applied to the live module where that is
//   known to be safe (LivePartState: the parachute's deploymentState).
//   Tested: (pending) a bot capsule under chutes watched by a spectator game.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
