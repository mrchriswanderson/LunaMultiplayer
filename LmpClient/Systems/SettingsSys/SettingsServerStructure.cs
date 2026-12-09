using CommNet;
using LmpCommon.Enums;

namespace LmpClient.Systems.SettingsSys
{
    public class SettingsServerStructure
    {
        public WarpMode WarpMode { get; set; } = WarpMode.Subspace;
        public GameParameters ServerParameters { get; set; }
        public GameParameters.AdvancedParams ServerAdvancedParameters { get; set; } = new GameParameters.AdvancedParams();
        public CommNetParams ServerCommNetParameters { get; set; } = new CommNetParams();
        public GameMode GameMode { get; set; }
        public TerrainQuality TerrainQuality { get; set; }
        public bool AllowCheats { get; set; }
        public bool AllowAdmin { get; set; }
        public bool AllowSackKerbals { get; set; }
        public int MaxNumberOfAsteroids { get; set; }
        public int MaxNumberOfComets { get; set; }
        public string ConsoleIdentifier { get; set; } = "";
        public GameDifficulty GameDifficulty { get; set; }
        public float SafetyBubbleDistance { get; set; } = 100f;
        public int MaxVesselParts { get; set; }
        public int VesselUpdatesMsInterval { get; set; }
        public int SecondaryVesselUpdatesMsInterval { get; set; }
        public int MinScreenshotIntervalMs { get; set; }
        public int MaxScreenshotWidth { get; set; }
        public int MaxScreenshotHeight { get; set; }
        public int MinCraftLibraryRequestIntervalMs { get; set; }
        public bool PrintMotdInChat { get; set; }

        // FORK: R4-43 (r4) -- the server's crew respawn rule: null = not set (the difficulty's own rule); -1 = no respawn
        //   (a lost kerbal is dead); 0 or more = the seconds of game time a lost kerbal stays missing
        public int? CrewRespawnSeconds { get; set; }

        /// <summary>FORK: R4-43 (r4) -- the rule in words: "off (-1)", "600 s" or "difficulty preset".</summary>
        public string CrewRespawnText => CrewRespawnSeconds == null ? "difficulty preset" : CrewRespawnSeconds == -1 ? "off (-1)" : $"{CrewRespawnSeconds} s";
    }
}
