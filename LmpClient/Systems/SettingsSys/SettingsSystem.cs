using LmpClient.Base;
using LmpClient.Network;
using LmpCommon.Enums;
using System.Text;

namespace LmpClient.Systems.SettingsSys
{
    public class SettingsSystem : MessageSystem<SettingsSystem, SettingsMessageSender, SettingsMessageHandler>
    {
        public static SettingStructure CurrentSettings { get; }
        public static SettingsServerStructure ServerSettings { get; private set; } = new SettingsServerStructure();

        private static readonly StringBuilder Builder = new StringBuilder();

        public override string SystemName { get; } = nameof(SettingsSystem);

        static SettingsSystem() => CurrentSettings = SettingsReadSaveHandler.ReadSettings();

        protected override void OnEnabled()
        {
            base.OnEnabled();
            // FORK: R4-43 (r4) -- KSP reads the game's parameters back from the save: the server's crew respawn rule is
            //   applied again after each scene load and each game load (a revert)
            GameEvents.onLevelWasLoadedGUIReady.Add(OnLevelLoaded);
            GameEvents.onGameStatePostLoad.Add(OnGameStateLoaded);
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            GameEvents.onLevelWasLoadedGUIReady.Remove(OnLevelLoaded);  // FORK: R4-43 (r4)
            GameEvents.onGameStatePostLoad.Remove(OnGameStateLoaded);
            ServerSettings = new SettingsServerStructure();
        }

        /// <summary>
        /// FORK: R4-43 (r4) -- the server's crew respawn rule (ServerSettings.CrewRespawnSeconds) over the given difficulty:
        /// MissingCrewsRespawn on unless the rule is -1, RespawnTimer the rule's seconds. Nothing when the server sets no rule.
        /// True when it changed a value.
        /// </summary>
        public static bool ApplyCrewRespawn(GameParameters parameters)
        {
            var seconds = ServerSettings.CrewRespawnSeconds;
            if (seconds == null || parameters?.Difficulty == null) return false;
            var respawn = seconds.Value != -1;
            if (parameters.Difficulty.MissingCrewsRespawn == respawn && parameters.Difficulty.RespawnTimer == seconds.Value) return false;
            parameters.Difficulty.MissingCrewsRespawn = respawn;
            parameters.Difficulty.RespawnTimer = seconds.Value;
            return true;
        }

        // FORK: R4-43 (r4) -- instance methods: KSP's EventData.Add reads the handler's Target, which a static method lacks
        //   (a NullReferenceException at every join, in SettingsSystem.OnEnabled)
        private void OnLevelLoaded(GameScenes scene) => ReapplyCrewRespawn($"the {scene} scene");

        private void OnGameStateLoaded(ConfigNode node) => ReapplyCrewRespawn("a game load");

        private static void ReapplyCrewRespawn(string after)
        {
            if (ApplyCrewRespawn(HighLogic.CurrentGame?.Parameters))
                LunaLog.Log($"[LMP]: Crew respawn: the server's rule ({ServerSettings.CrewRespawnText}) applied again after {after}");
        }

        public static void SaveSettings()
        {
            SettingsReadSaveHandler.SaveSettings(CurrentSettings);
        }

        public static bool ValidateSettings()
        {
            Builder.Length = 0;
            var validationResult = true;

            if (ServerSettings.TerrainQuality != TerrainQuality.Ignore && (int)ServerSettings.TerrainQuality != PQSCache.PresetList.presetIndex)
            {
                validationResult = false;
                Builder.Append($"Your terrain quality: {(TerrainQuality)PQSCache.PresetList.presetIndex} does not match the server quality: {ServerSettings.TerrainQuality}.");
            }

            if (!validationResult)
            {
                NetworkConnection.Disconnect(Builder.ToString());
            }

            return validationResult;
        }
    }
}
