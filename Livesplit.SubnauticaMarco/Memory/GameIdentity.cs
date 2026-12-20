using LiveSplit.SubnauticaTracker.Versions;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace LiveSplit.SubnauticaMarco.Memory
{
    internal enum SupportedGame
    {
        Subnautica,
        BelowZero
    }

    internal enum SupportedBuild
    {
        Unknown,
        Subnautica2018,
        Subnautica2021,
        Subnautica2023,
        Subnautica2025,
        BelowZero2019,
        BelowZero2021,
        BelowZero2025
    }

    internal sealed class GameIdentity
    {
        public SupportedGame Game { get; private set; }
        public SupportedBuild Build { get; private set; }
        public string GameName { get; private set; }
        public string VersionName { get; private set; }
        public bool IsBelowZero => Game == SupportedGame.BelowZero;
        public bool IsLegacy => Build == SupportedBuild.Subnautica2018
            || Build == SupportedBuild.Subnautica2021
            || Build == SupportedBuild.BelowZero2019
            || Build == SupportedBuild.BelowZero2021;

        public static GameIdentity FromSubnautica(GameVersionInfo version)
        {
            SupportedBuild build;
            switch (version.Version)
            {
                case SubnauticaVersion.Build2018: build = SupportedBuild.Subnautica2018; break;
                case SubnauticaVersion.Build2021: build = SupportedBuild.Subnautica2021; break;
                case SubnauticaVersion.Build2023: build = SupportedBuild.Subnautica2023; break;
                case SubnauticaVersion.Build2025: build = SupportedBuild.Subnautica2025; break;
                default: build = SupportedBuild.Unknown; break;
            }

            return new GameIdentity
            {
                Game = SupportedGame.Subnautica,
                Build = build,
                GameName = "Subnautica",
                VersionName = version.DisplayName
            };
        }

        public static GameIdentity DetectBelowZero(Process process)
        {
            string root = Path.GetDirectoryName(process.MainModule.FileName);
            string metadata = ReadText(Path.Combine(root, "BZVersion.info"));
            int year = FindBuildYear(root, metadata);
            SupportedBuild build = year <= 2019
                ? SupportedBuild.BelowZero2019
                : year <= 2021
                    ? SupportedBuild.BelowZero2021
                    : SupportedBuild.BelowZero2025;

            return new GameIdentity
            {
                Game = SupportedGame.BelowZero,
                Build = build,
                GameName = "Subnautica: Below Zero",
                VersionName = build == SupportedBuild.BelowZero2019
                    ? "February 2019"
                    : build == SupportedBuild.BelowZero2021
                        ? "August 2021"
                        : "October 2025"
            };
        }

        private static int FindBuildYear(string root, string metadata)
        {
            if (metadata.IndexOf("2019", StringComparison.OrdinalIgnoreCase) >= 0)
                return 2019;
            if (metadata.IndexOf("2021", StringComparison.OrdinalIgnoreCase) >= 0)
                return 2021;
            if (metadata.IndexOf("2025", StringComparison.OrdinalIgnoreCase) >= 0)
                return 2025;

            string[] paths =
            {
                Path.Combine(root, "__buildtime.txt"),
                Path.Combine(root, "SubnauticaZero_Data", "StreamingAssets", "__buildtime.txt")
            };

            foreach (string path in paths)
            {
                string value = ReadText(path).Trim();
                DateTime date;
                if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                    return date.Year;
            }

            return 2025;
        }

        private static string ReadText(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path) : string.Empty; }
            catch { return string.Empty; }
        }
    }
}
