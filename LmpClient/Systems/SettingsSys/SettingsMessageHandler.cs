using CommNet;
using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Settings;
using LmpCommon.Message.Interface;
using System.Collections.Concurrent;

namespace LmpClient.Systems.SettingsSys
{
    public class SettingsMessageHandler : SubSystem<SettingsSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is SettingsReplyMsgData msgData)) return;

            SettingsSystem.ServerSettings.WarpMode = msgData.WarpMode;
            SettingsSystem.ServerSettings.GameMode = msgData.GameMode;
            SettingsSystem.ServerSettings.TerrainQuality = msgData.TerrainQuality;
            SettingsSystem.ServerSettings.AllowCheats = msgData.AllowCheats;
            SettingsSystem.ServerSettings.AllowAdmin = msgData.AllowAdmin;
            SettingsSystem.ServerSettings.AllowSackKerbals = msgData.AllowSackKerbals;
            SettingsSystem.ServerSettings.MaxNumberOfAsteroids = msgData.MaxNumberOfAsteroids;
            SettingsSystem.ServerSettings.MaxNumberOfComets = msgData.MaxNumberOfComets;
            SettingsSystem.ServerSettings.ConsoleIdentifier = msgData.ConsoleIdentifier;
            SettingsSystem.ServerSettings.SafetyBubbleDistance = msgData.SafetyBubbleDistance;
            SettingsSystem.ServerSettings.MaxVesselParts = msgData.MaxVesselParts;
            SettingsSystem.ServerSettings.VesselUpdatesMsInterval = msgData.VesselUpdatesMsInterval;
            SettingsSystem.ServerSettings.SecondaryVesselUpdatesMsInterval = msgData.SecondaryVesselUpdatesMsInterval;
            SettingsSystem.ServerSettings.GameDifficulty = msgData.GameDifficulty;
            SettingsSystem.ServerSettings.MinScreenshotIntervalMs = msgData.MinScreenshotIntervalMs;
            SettingsSystem.ServerSettings.MaxScreenshotWidth = msgData.MaxScreenshotWidth;
            SettingsSystem.ServerSettings.MaxScreenshotHeight = msgData.MaxScreenshotHeight;
            SettingsSystem.ServerSettings.MinCraftLibraryRequestIntervalMs = msgData.MinScreenshotIntervalMs;
            SettingsSystem.ServerSettings.PrintMotdInChat = msgData.PrintMotdInChat;
            SettingsSystem.ServerSettings.CrewRespawnSeconds = msgData.CrewRespawnSeconds; // FORK: R4-43 (r4)

            SettingsSystem.ServerSettings.ServerParameters =
                GameParameters.GetDefaultParameters(
                    MainSystem.Singleton.ConvertGameMode(SettingsSystem.ServerSettings.GameMode),
                    (GameParameters.Preset)SettingsSystem.ServerSettings.GameDifficulty);

            if (SettingsSystem.ServerSettings.GameDifficulty == GameDifficulty.Custom)
            {
                SettingsSystem.ServerSettings.ServerParameters = new GameParameters
                {
                    preset = GameParameters.Preset.Custom,
                    Difficulty =
                    {
                        AllowOtherLaunchSites = msgData.AllowOtherLaunchSites,
                        AllowStockVessels = msgData.AllowStockVessels,
                        AutoHireCrews = msgData.AutoHireCrews,
                        BypassEntryPurchaseAfterResearch = msgData.BypassEntryPurchaseAfterResearch,
                        IndestructibleFacilities = msgData.IndestructibleFacilities,
                        MissingCrewsRespawn = msgData.MissingCrewsRespawn,
                        ReentryHeatScale = msgData.ReentryHeatScale,
                        ResourceAbundance = msgData.ResourceAbundance,
                        RespawnTimer = msgData.RespawnTimer,
                        EnableCommNet = msgData.EnableCommNet
                    },
                    Career =
                    {
                        FundsGainMultiplier = msgData.FundsGainMultiplier,
                        FundsLossMultiplier = msgData.FundsLossMultiplier,
                        RepGainMultiplier = msgData.RepGainMultiplier,
                        RepLossMultiplier = msgData.RepLossMultiplier,
                        RepLossDeclined = msgData.RepLossDeclined,
                        ScienceGainMultiplier = msgData.ScienceGainMultiplier,
                        StartingFunds = msgData.StartingFunds,
                        StartingReputation = msgData.StartingReputation,
                        StartingScience = msgData.StartingScience
                    },
                    Flight =
                    {
                        CanRestart = msgData.CanRevert,
                        CanLeaveToEditor = msgData.CanRevert
                    }
                };

                SettingsSystem.ServerSettings.ServerCommNetParameters = new CommNetParams
                {
                    requireSignalForControl = msgData.RequireSignalForControl,
                    DSNModifier = msgData.DsnModifier,
                    rangeModifier = msgData.RangeModifier,
                    occlusionMultiplierVac = msgData.OcclusionMultiplierVac,
                    occlusionMultiplierAtm = msgData.OcclusionMultiplierAtm,
                    enableGroundStations = msgData.EnableGroundStations,
                    plasmaBlackout = msgData.PlasmaBlackout
                };
            }

            // FORK: R4-312 (r4) -- the server's advanced settings (Kerbal and part G-limits, pressure limits, kerbal experience, ...)
            // in every difficulty when the server sends them so (AdvancedInEveryDifficulty). Upstream filled them only in Custom: a
            // Normal server's games got a blank AdvancedParams (Kerbal G-limits off) whatever GameplaySettings.xml said, and
            // SetAdvancedParams then wrote that blank into every game. An older server fills them only in Custom: kept as it was
            if (SettingsSystem.ServerSettings.GameDifficulty == GameDifficulty.Custom || msgData.AdvancedInEveryDifficulty)
            {
                SettingsSystem.ServerSettings.ServerAdvancedParameters = new GameParameters.AdvancedParams
                {
                    ActionGroupsAlways = msgData.ActionGroupsAlways,
                    GKerbalLimits = msgData.GKerbalLimits,
                    GPartLimits = msgData.GPartLimits,
                    KerbalGToleranceMult = msgData.KerbalGToleranceMult,
                    PressurePartLimits = msgData.PressurePartLimits,
                    AllowNegativeCurrency = msgData.AllowNegativeCurrency,
                    EnableKerbalExperience = msgData.EnableKerbalExperience,
                    ImmediateLevelUp = msgData.ImmediateLevelUp,
                    ResourceTransferObeyCrossfeed = msgData.ResourceTransferObeyCrossfeed,
                    BuildingImpactDamageMult = msgData.BuildingImpactDamageMult,
                    PartUpgradesInCareer = msgData.PartUpgradesInCareerAndSandbox,
                    PartUpgradesInSandbox = msgData.PartUpgradesInCareerAndSandbox,
                    EnableFullSASInSandbox = msgData.EnableFullSASInSandbox,
                };
            }
            else SettingsSystem.ServerSettings.ServerAdvancedParameters = new GameParameters.AdvancedParams();   // a server before: none kept
            LunaLog.Log("[LMP]: Advanced settings: " + (SettingsSystem.ServerSettings.GameDifficulty == GameDifficulty.Custom || msgData.AdvancedInEveryDifficulty ? "the server's" : "the game's defaults (an older server on a preset)")
                + $" (Kerbal G-limits {SettingsSystem.ServerSettings.ServerAdvancedParameters.GKerbalLimits}, tolerance x{SettingsSystem.ServerSettings.ServerAdvancedParameters.KerbalGToleranceMult}, part G-limits {SettingsSystem.ServerSettings.ServerAdvancedParameters.GPartLimits}, "
                + $"pressure limits {SettingsSystem.ServerSettings.ServerAdvancedParameters.PressurePartLimits}, kerbal experience {SettingsSystem.ServerSettings.ServerAdvancedParameters.EnableKerbalExperience})");   // FORK: R4-312 (r4)

            //Never allow quickload, it's useless in a multiplayer game
            SettingsSystem.ServerSettings.ServerParameters.Flight.CanQuickLoad = false;

            // FORK: R4-43 (r4) -- the server's crew respawn rule over the difficulty (preset or Custom), when the server sets one
            SettingsSystem.ApplyCrewRespawn(SettingsSystem.ServerSettings.ServerParameters);
            LunaLog.Log(SettingsSystem.ServerSettings.CrewRespawnSeconds == null
                ? "[LMP]: Crew respawn: difficulty preset (the server sets no rule)"
                : $"[LMP]: Crew respawn: {SettingsSystem.ServerSettings.CrewRespawnText}, the server's rule (MissingCrewsRespawn " +
                  $"{SettingsSystem.ServerSettings.ServerParameters.Difficulty.MissingCrewsRespawn}, RespawnTimer {SettingsSystem.ServerSettings.ServerParameters.Difficulty.RespawnTimer})");

            MainSystem.NetworkState = ClientState.SettingsSynced;
        }
    }
}
