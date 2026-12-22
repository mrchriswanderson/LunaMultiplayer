using LmpCommon.Enums;
using Server.Log;
using Server.Settings.Base;
using Server.Settings.Definition;
using Server.Settings.Structures;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Server.Settings
{
    public static class SettingsHandler
    {
        public static void LoadSettings()
        {
            foreach (var type in Assembly.GetExecutingAssembly().GetTypes().Where(t => typeof(ISettings).IsAssignableFrom(t) && !t.IsAbstract))
            {
                if (type == typeof(GameplaySettings))
                    continue;

                var instance = Activator.CreateInstance(type);
                ((ISettings)instance).Load();
            }

            //Load the gameplay settings last so we have the GeneralSettings.SettingsStore.GameDifficulty defined
            new GameplaySettings().Load();
        }

        public static void ValidateDifficultySettings()
        {
            if (GeneralSettings.SettingsStore.GameDifficulty == GameDifficulty.Custom)
                return;

            if (GeneralSettings.SettingsStore.GameDifficulty != GameDifficulty.Custom &&
                HasDifferencesAgainstGivenSetting(GeneralSettings.SettingsStore.GameDifficulty))
            {
                LunaLog.Info("Your GameplaySettings file is different than your GeneralSettings - Difficulty value. " +
                                "So the difficulty setting will be set as \"Custom\". " +
                                $"In case you want to use the default setting values for {GeneralSettings.SettingsStore.GameDifficulty}. " +
                                $"Remove the GameplaySettings.xml file so it's recreated again");

                GeneralSettings.SettingsStore.GameDifficulty = GameDifficulty.Custom;
            }
        }

        // FORK: R4-312 (r4) -- settings read in every difficulty are no difference from the preset: the crew respawn rule (R4-43)
        // and the advanced block, which SettingsMsgReader now sends in every difficulty. Before, Kerbal G-limits on in the file made a
        // Normal server Custom, and Custom also gives every game the file's RespawnTime (2) as its respawn timer: 2 s, not Normal's own
        private static readonly HashSet<string> ReadInEveryDifficulty = new HashSet<string>
        {
            nameof(GameplaySettingsDefinition.CrewRespawnSeconds),
            nameof(GameplaySettingsDefinition.ActionGroupsAlways),
            nameof(GameplaySettingsDefinition.GKerbalLimits),
            nameof(GameplaySettingsDefinition.GPartLimits),
            nameof(GameplaySettingsDefinition.KerbalGToleranceMult),
            nameof(GameplaySettingsDefinition.PressurePartLimits),
            nameof(GameplaySettingsDefinition.KerbalExp),
            nameof(GameplaySettingsDefinition.ImmediateLevelUp),
            nameof(GameplaySettingsDefinition.AllowNegativeCurrency),
            nameof(GameplaySettingsDefinition.ObeyCrossfeedRules),
            nameof(GameplaySettingsDefinition.BuildingDamageMultiplier),
            nameof(GameplaySettingsDefinition.PartUpgrades),
            nameof(GameplaySettingsDefinition.EnableFullSASInSandbox),
        };

        private static bool HasDifferencesAgainstGivenSetting(GameDifficulty difficulty)
        {
            var definition = new GameplaySettingsDefinition();
            switch (difficulty)
            {
                case GameDifficulty.Easy:
                    definition.SetEasy();
                    break;
                case GameDifficulty.Normal:
                    definition.SetNormal();
                    break;
                case GameDifficulty.Moderate:
                    definition.SetModerate();
                    break;
                case GameDifficulty.Hard:
                    definition.SetHard();
                    break;
            }

            return typeof(GameplaySettingsDefinition).GetProperties()
                .Where(p => !ReadInEveryDifficulty.Contains(p.Name)) // FORK: R4-43, R4-312 (r4) -- read in every difficulty: not a difference from the preset
                .Select(p => new
                {
                    value = p.GetValue(GameplaySettings.SettingsStore).ToString(),
                    defaultVal = p.GetValue(definition).ToString()
                })
                .Any(v => v.value != v.defaultVal);
        }
    }
}
