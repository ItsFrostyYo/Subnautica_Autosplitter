using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace LiveSplit.SubnauticaTracker.Versions
{
    internal enum TrackerGame
    {
        Subnautica,
        BelowZero
    }

    internal enum BelowZeroVersion
    {
        August2021,
        October2025
    }

    internal sealed class TrackerGameVersion
    {
        public TrackerGame Game { get; set; }
        public SubnauticaVersion SubnauticaVersion { get; set; }
        public BelowZeroVersion BelowZeroVersion { get; set; }
        public string GameRoot { get; set; }
        public string AssemblyPath { get; set; }
        public bool ExactMatch { get; set; }

        public bool IsBelowZero => Game == TrackerGame.BelowZero;
        public bool SupportsExplosionTime => !IsBelowZero;
        public bool SupportsBulbTimer => !IsBelowZero;
        public bool ExcludesIntroDamage => !IsBelowZero;
        public string GameName => IsBelowZero ? "Subnautica: Below Zero" : "Subnautica";
        public string DisplayName => IsBelowZero
            ? "Below Zero " + (BelowZeroVersion == BelowZeroVersion.August2021 ? "2021" : "2025")
            : GetSubnauticaDisplayName(SubnauticaVersion);

        private static string GetSubnauticaDisplayName(SubnauticaVersion version)
        {
            switch (version)
            {
                case SubnauticaVersion.Build2018: return "2018";
                case SubnauticaVersion.Build2021: return "2021";
                case SubnauticaVersion.Build2023: return "2023";
                case SubnauticaVersion.Build2025: return "2025";
                default: return "Compatible";
            }
        }
    }

    internal static class TrackerGameVersionDetector
    {
        private static readonly IDictionary<string, BelowZeroVersion> KnownBelowZeroHashes =
            new Dictionary<string, BelowZeroVersion>(StringComparer.OrdinalIgnoreCase)
            {
                { "422B2504908E6DB999AF6909122467B3CF942BCA1F5A19E1E6966EF9A9F6FE06", BelowZeroVersion.August2021 },
                { "8893317746763226CF8F3976C73E8905FF52C0EA2A9D9AE09FB29FEF1B9DD93A", BelowZeroVersion.October2025 }
            };

        public static TrackerGameVersion Detect(Process process)
        {
            string processName = process.ProcessName;
            if (processName.Equals("SubnauticaZero", StringComparison.OrdinalIgnoreCase))
                return DetectBelowZero(process);

            GameVersionInfo version = GameVersionDetector.Detect(process);
            return new TrackerGameVersion
            {
                Game = TrackerGame.Subnautica,
                SubnauticaVersion = version.Version,
                GameRoot = version.GameRoot,
                AssemblyPath = version.AssemblyPath,
                ExactMatch = version.ExactMatch
            };
        }

        private static TrackerGameVersion DetectBelowZero(Process process)
        {
            string executable = process.MainModule.FileName;
            string root = Path.GetDirectoryName(executable);
            string assembly = Path.Combine(root, "SubnauticaZero_Data", "Managed", "Assembly-CSharp.dll");
            BelowZeroVersion version = BelowZeroVersion.October2025;
            bool exact = File.Exists(assembly)
                && KnownBelowZeroHashes.TryGetValue(ComputeSha256(assembly), out version);

            if (!exact)
                version = ReadBuildYear(root) <= 2021
                    ? BelowZeroVersion.August2021
                    : BelowZeroVersion.October2025;

            return new TrackerGameVersion
            {
                Game = TrackerGame.BelowZero,
                BelowZeroVersion = version,
                GameRoot = root,
                AssemblyPath = assembly,
                ExactMatch = exact
            };
        }

        private static int ReadBuildYear(string root)
        {
            string buildTime = ReadText(Path.Combine(
                root,
                "SubnauticaZero_Data",
                "StreamingAssets",
                "__buildtime.txt"));
            Match year = Regex.Match(buildTime, @"\b(20\d{2})\b");
            if (year.Success)
                return int.Parse(year.Groups[1].Value);

            return 2025;
        }

        private static string ComputeSha256(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
        }

        private static string ReadText(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path) : string.Empty; }
            catch { return string.Empty; }
        }
    }
}
