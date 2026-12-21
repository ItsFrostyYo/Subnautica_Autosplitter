using LiveSplit.SubnauticaTracker.Versions;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LiveSplit.SubnauticaTracker.Catalogs.BelowZero
{
    internal static class BelowZeroCatalog
    {
        // TechTypes retained by the game but absent from the community's
        // obtainable 100% checklist. These include obsolete equipment, legacy
        // base-piece internals, and cooked/cured item recipes.
        private static readonly HashSet<int> ExcludedBlueprints = new HashSet<int>
        {
            (int)BelowZeroBlueprint.Nanowires,
            (int)BelowZeroBlueprint.PlasteelTank,
            (int)BelowZeroBlueprint.UltraGlideFins,
            (int)BelowZeroBlueprint.Spotlight,
            (int)BelowZeroBlueprint.CurrentGenerator,
            (int)BelowZeroBlueprint.FiltrationMachine,
            (int)BelowZeroBlueprint.LootSensorMetal,
            (int)BelowZeroBlueprint.LootSensorLithium,
            (int)BelowZeroBlueprint.SeaTruckUpgradeEnergyEfficiency,
            (int)BelowZeroBlueprint.DisinfectedWater,
            (int)BelowZeroBlueprint.CookedBladderfish,
            (int)BelowZeroBlueprint.CookedBoomerang,
            (int)BelowZeroBlueprint.CookedHoopfish,
            (int)BelowZeroBlueprint.CookedSpinefish,
            (int)BelowZeroBlueprint.CookedSpinnerfish,
            (int)BelowZeroBlueprint.CookedSymbiote,
            (int)BelowZeroBlueprint.CookedArcticPeeper,
            (int)BelowZeroBlueprint.CookedArrowRay,
            (int)BelowZeroBlueprint.CookedNootFish,
            (int)BelowZeroBlueprint.CookedTriops,
            (int)BelowZeroBlueprint.CookedFeatherFish,
            (int)BelowZeroBlueprint.CookedFeatherFishRed,
            (int)BelowZeroBlueprint.CookedDiscusFish,
            (int)BelowZeroBlueprint.CuredBladderfish,
            (int)BelowZeroBlueprint.CuredBoomerang,
            (int)BelowZeroBlueprint.CuredHoopfish,
            (int)BelowZeroBlueprint.CuredSpinefish,
            (int)BelowZeroBlueprint.CuredSpinnerfish,
            (int)BelowZeroBlueprint.CuredSymbiote,
            (int)BelowZeroBlueprint.CuredArcticPeeper,
            (int)BelowZeroBlueprint.CuredArrowRay,
            (int)BelowZeroBlueprint.CuredNootFish,
            (int)BelowZeroBlueprint.CuredTriops,
            (int)BelowZeroBlueprint.CuredFeatherFish,
            (int)BelowZeroBlueprint.CuredFeatherFishRed,
            (int)BelowZeroBlueprint.CuredDiscusFish,
            (int)BelowZeroBlueprint.BaseWall,
            (int)BelowZeroBlueprint.BaseDoor,
            (int)BelowZeroBlueprint.BaseCorridor,
            (int)BelowZeroBlueprint.BaseCorridorGlass,
            (int)BelowZeroBlueprint.BasePipeConnector,
            (int)BelowZeroBlueprint.BaseWallFoundation,
            (int)BelowZeroBlueprint.RocketBaseLadder
        };

        // Present in the raw PDA mapping/localization but omitted from the
        // official obtainable list for both supported versions.
        private static readonly HashSet<string> ExcludedDatabanks =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Airsack",
                "Alterra_Parvan_Logs",
                "Alterra_Sam_WorkPenglings",
                "AlterraBaseClue",
                "FlashlightHelmet",
                "FloatingTechSite_PDA",
                "IceBubble",
                "Journal_Intro_Crashed",
                "Journal_Intro_Pod",
                "Journal_Marg_SpyPenglingBits",
                "Journal_Marg_SpyPenglingData",
                "Journal_MonkeyGiftRock",
                "Journal_SamPhi",
                "MetalDetectorFragment",
                "PrecursorPowerRoom",
                "PrecursorPsychology",
                "PrecursorTechGeneric",
                "Pregame_Potato_Photo",
                "Pregame_Sam_Location",
                "Prop_SamNecklace",
                "RepulsionCannon",
                "Robin_Journal_Fins",
                "Spotlight",
                "SuitBoosterTank",
                "TeleportationTool",
                "VMS"
            };

        private static readonly HashSet<string> Post2021Databanks =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Airpumps",
                "Aquarium",
                "Bioreactor",
                "GenericCage",
                "MapRoom",
                "MoonpoolExpansion",
                "SeaTruckTeleportationModule",
                "ThermalSpireBarnacle",
                "UnknownEgg"
            };

        private static readonly HashSet<int> August2021Blueprints = BuildBlueprints(BelowZeroVersion.August2021);
        private static readonly HashSet<int> October2025Blueprints = BuildBlueprints(BelowZeroVersion.October2025);
        private static readonly HashSet<string> August2021Databanks = BuildDatabanks(BelowZeroVersion.August2021);
        private static readonly HashSet<string> October2025Databanks = BuildDatabanks(BelowZeroVersion.October2025);

        public static HashSet<int> CreateBlueprints(BelowZeroVersion version)
        {
            return new HashSet<int>(version == BelowZeroVersion.August2021
                ? August2021Blueprints
                : October2025Blueprints);
        }

        public static bool IsTrackedDatabank(string key, BelowZeroVersion version)
        {
            return !string.IsNullOrWhiteSpace(key)
                && (version == BelowZeroVersion.August2021
                    ? August2021Databanks
                    : October2025Databanks).Contains(key);
        }

        public static HashSet<string> CreateDatabanks(BelowZeroVersion version)
        {
            return new HashSet<string>(version == BelowZeroVersion.August2021
                ? August2021Databanks
                : October2025Databanks, StringComparer.OrdinalIgnoreCase);
        }

        private static HashSet<int> BuildBlueprints(BelowZeroVersion version)
        {
            var result = new HashSet<int>(Enum.GetValues(typeof(BelowZeroBlueprint))
                .Cast<BelowZeroBlueprint>()
                .Where(value => value != BelowZeroBlueprint.None)
                .Select(value => (int)value));

            result.ExceptWith(ExcludedBlueprints);

            if (version == BelowZeroVersion.August2021)
                result.Remove((int)BelowZeroBlueprint.BaseMoonpoolExpansion);
            return result;
        }

        private static HashSet<string> BuildDatabanks(BelowZeroVersion version)
        {
            var result = new HashSet<string>(Enum.GetNames(typeof(BelowZeroDatabank))
                .Where(value => !value.Equals(nameof(BelowZeroDatabank.None), StringComparison.Ordinal)),
                StringComparer.OrdinalIgnoreCase);

            result.ExceptWith(ExcludedDatabanks);

            if (version == BelowZeroVersion.August2021)
                result.ExceptWith(Post2021Databanks);
            return result;
        }

        public static string NormalizeDatabankKey(string key)
        {
            if (string.IsNullOrEmpty(key))
                return key;

            if (key.Equals("Airsack", StringComparison.OrdinalIgnoreCase))
                return "Bladderfish";
            if (key.Equals("Journal_MonkeyGiftRock", StringComparison.OrdinalIgnoreCase))
                return "Journal_MonkeyGift";
            return key;
        }

        public static HashSet<int> CreateAchievements()
        {
            return new HashSet<int>(Enum.GetValues(typeof(BelowZeroAchievement))
                .Cast<BelowZeroAchievement>()
                .Where(value => value != BelowZeroAchievement.None)
                .Select(value => (int)value));
        }
    }
}
