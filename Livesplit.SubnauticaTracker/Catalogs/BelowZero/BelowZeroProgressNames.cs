using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace LiveSplit.SubnauticaTracker.Catalogs.BelowZero
{
    internal static class BelowZeroProgressNames
    {
        private static readonly IDictionary<int, string> AchievementNames =
            new Dictionary<int, string>
            {
                { 1, "Drop in the Ocean" },
                { 2, "Like Riding a Bike" },
                { 3, "Truckin'" },
                { 4, "Jukebox Hero" },
                { 5, "Dressed For The Weather" },
                { 6, "Spy Pengling" },
                { 7, "Necessary Repairs" },
                { 8, "Xenobiology" },
                { 9, "Finding the Cure" },
                { 10, "Another Survivor" },
                { 11, "Pirate Radio" },
                { 12, "Out of Mind" },
                { 13, "Into the Unknown" }
            };

        public static string GetBlueprintName(int id)
        {
            string displayName;
            if (BelowZeroDisplayNames.TryGetBlueprintName(id, out displayName))
                return displayName;

            string name = Enum.GetName(typeof(BelowZeroBlueprint), id)
                ?? Enum.GetName(typeof(BelowZeroTechType), id);
            return name == null ? "TechType " + id : Humanize(name);
        }

        public static string GetTechTypeName(int id)
        {
            return Enum.GetName(typeof(BelowZeroTechType), id) ?? "TechType";
        }

        public static string GetDatabankName(string key)
        {
            string displayName;
            if (BelowZeroDisplayNames.TryGetDatabankName(key, out displayName))
                return displayName;

            return string.IsNullOrWhiteSpace(key) ? string.Empty : Humanize(key);
        }

        public static bool TryGetDatabankTechType(string key, out BelowZeroTechType techType)
        {
            if (string.Equals(key, nameof(BelowZeroDatabank.MoonpoolExpansion), StringComparison.OrdinalIgnoreCase))
            {
                techType = BelowZeroTechType.BaseMoonpoolExpansion;
                return true;
            }

            return Enum.TryParse(key, true, out techType);
        }

        public static string GetAchievementName(int id)
        {
            string value;
            return AchievementNames.TryGetValue(id, out value) ? value : "Achievement " + id;
        }

        private static string Humanize(string value)
        {
            return Regex.Replace(value.Replace('_', ' '), "(?<=[a-z0-9])(?=[A-Z])", " ");
        }
    }
}
