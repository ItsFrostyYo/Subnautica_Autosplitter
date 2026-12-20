using LiveSplit.SubnauticaMarco.Configuration;
using LiveSplit.SubnauticaMarco.Memory;
using System.Drawing;

namespace LiveSplit.SubnauticaMarco.Macros
{
    internal sealed class MacroProfile
    {
        public Point Quit { get; private set; }
        public Point ConfirmQuit { get; private set; }
        public Point ConfirmQuitAgain { get; private set; }
        public Point Play { get; private set; }
        public Point NewGame { get; private set; }
        public Point GameMode { get; private set; }
        public bool HasNewGame { get; private set; }

        public static MacroProfile Create(GameIdentity game, ResetGameMode requestedMode)
        {
            if (game.IsBelowZero)
                return CreateBelowZero(game, requestedMode);

            bool modern = game.Build == SupportedBuild.Subnautica2023
                || game.Build == SupportedBuild.Subnautica2025;
            ResetGameMode mode = ResolveMode(requestedMode, modern);

            MacroProfile profile;
            if (modern)
            {
                profile = new MacroProfile
                {
                    Quit = new Point(mode == ResetGameMode.Hardcore ? 1067 : 1021, mode == ResetGameMode.Hardcore ? 691 : 728),
                    ConfirmQuit = new Point(903, 568),
                    ConfirmQuitAgain = new Point(830, 623),
                    Play = new Point(635, 728),
                    NewGame = new Point(1300, 569),
                    GameMode = GetModernModePoint(mode),
                    HasNewGame = true
                };
            }
            else
            {
                bool betterRng = IsBetterRng(requestedMode);
                profile = new MacroProfile
                {
                    Quit = new Point(mode == ResetGameMode.Hardcore ? 1052 : mode == ResetGameMode.Creative ? 1012 : 1020,
                        mode == ResetGameMode.Hardcore ? 662 : mode == ResetGameMode.Creative ? 686 : 689),
                    ConfirmQuit = new Point(893, 553),
                    ConfirmQuitAgain = new Point(830, 623),
                    Play = new Point(635, 795),
                    NewGame = betterRng ? new Point(1157, 662) : new Point(1373, 540),
                    GameMode = GetLegacyModePoint(mode),
                    HasNewGame = true
                };
            }

            if (IsFilteredSeed(requestedMode))
            {
                profile.Play = new Point(644, 715);
                profile.NewGame = new Point(1182, 912);

                if (requestedMode == ResetGameMode.FilteredSeedHardcore)
                {
                    profile.GameMode = modern
                        ? GetModernModePoint(ResetGameMode.Freedom)
                        : GetLegacyModePoint(ResetGameMode.Freedom);
                }
                else if (requestedMode == ResetGameMode.FilteredSeedCreative)
                {
                    profile.GameMode = modern
                        ? GetModernModePoint(ResetGameMode.Hardcore)
                        : GetLegacyModePoint(ResetGameMode.Hardcore);
                }
            }
            else if (requestedMode == ResetGameMode.EndSegmentPractice)
            {
                profile.Play = new Point(624, 636);
                profile.GameMode = new Point(1173, 555);
                profile.HasNewGame = false;
            }

            return profile;
        }

        private static MacroProfile CreateBelowZero(GameIdentity game, ResetGameMode requestedMode)
        {
            ResetGameMode mode = ResolveBelowZeroMode(requestedMode);
            bool legacy = game.Build == SupportedBuild.BelowZero2019
                || game.Build == SupportedBuild.BelowZero2021;

            return new MacroProfile
            {
                Quit = legacy
                    ? new Point(961, 689)
                    : new Point(mode == ResetGameMode.Hardcore ? 1067 : mode == ResetGameMode.Survival ? 1005 : 1021,
                        mode == ResetGameMode.Hardcore ? 691 : 728),
                ConfirmQuit = new Point(903, 568),
                ConfirmQuitAgain = new Point(830, 623),
                Play = new Point(635, 728),
                NewGame = new Point(1300, 569),
                GameMode = GetModernModePoint(mode),
                HasNewGame = true
            };
        }

        private static Point GetLegacyModePoint(ResetGameMode mode)
        {
            switch (mode)
            {
                case ResetGameMode.Hardcore: return new Point(1107, 754);
                case ResetGameMode.Creative: return new Point(1184, 911);
                case ResetGameMode.Freedom: return new Point(1157, 662);
                default: return new Point(1403, 537);
            }
        }

        private static Point GetModernModePoint(ResetGameMode mode)
        {
            switch (mode)
            {
                case ResetGameMode.Hardcore: return new Point(1093, 781);
                case ResetGameMode.Creative: return new Point(1125, 878);
                case ResetGameMode.Freedom: return new Point(1154, 674);
                default: return new Point(986, 552);
            }
        }

        private static ResetGameMode ResolveMode(ResetGameMode mode, bool modern)
        {
            switch (mode)
            {
                case ResetGameMode.FilteredSeedHardcore: return ResetGameMode.Hardcore;
                case ResetGameMode.FilteredSeedCreative: return ResetGameMode.Creative;
                case ResetGameMode.FilteredSeedSurvival:
                case ResetGameMode.EndSegmentPractice: return ResetGameMode.Survival;
            }

            if (!modern)
                return mode;

            switch (mode)
            {
                case ResetGameMode.BetterRngHardcore: return ResetGameMode.Hardcore;
                case ResetGameMode.BetterRngCreative: return ResetGameMode.Creative;
                case ResetGameMode.BetterRngSurvival: return ResetGameMode.Survival;
                default: return mode;
            }
        }

        private static ResetGameMode ResolveBelowZeroMode(ResetGameMode mode)
        {
            switch (mode)
            {
                case ResetGameMode.BetterRngHardcore:
                case ResetGameMode.FilteredSeedHardcore:
                    return ResetGameMode.Hardcore;
                case ResetGameMode.BetterRngCreative:
                case ResetGameMode.FilteredSeedCreative:
                    return ResetGameMode.Creative;
                case ResetGameMode.BetterRngSurvival:
                case ResetGameMode.FilteredSeedSurvival:
                case ResetGameMode.EndSegmentPractice:
                    return ResetGameMode.Survival;
                default:
                    return mode;
            }
        }

        private static bool IsBetterRng(ResetGameMode mode)
        {
            return mode == ResetGameMode.BetterRngSurvival
                || mode == ResetGameMode.BetterRngHardcore
                || mode == ResetGameMode.BetterRngCreative;
        }

        private static bool IsFilteredSeed(ResetGameMode mode)
        {
            return mode == ResetGameMode.FilteredSeedSurvival
                || mode == ResetGameMode.FilteredSeedHardcore
                || mode == ResetGameMode.FilteredSeedCreative;
        }
    }
}
