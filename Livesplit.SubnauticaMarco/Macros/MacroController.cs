using LiveSplit.SubnauticaMarco.Configuration;
using LiveSplit.SubnauticaMarco.Input;
using LiveSplit.SubnauticaMarco.Memory;
using System;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveSplit.SubnauticaMarco.Macros
{
    internal sealed class MacroController : IDisposable
    {
        private readonly object sync = new object();
        private readonly SubnauticaMemory memory = new SubnauticaMemory();
        private readonly HotkeyWindow hotkeyWindow;
        private readonly SafetyLoop safetyLoop;
        private CancellationTokenSource cancellation;
        private Task activeTask;
        private int pendingHotkey;
        private int registeredHotkey;
        private bool hotkeyCaptureActive;
        private bool waitForHotkeyRelease;
        private bool running;
        private MacroConfiguration latestConfiguration;
        private string activity = string.Empty;
        private int repeatedResets;
        private int scanInProgress;
        private DateTime nextSaveScanUtc;
        private bool autoDeletionPreviouslyEnabled;
        private string lastSaveMonitorIssue;
        private readonly object saveSync = new object();
        private static readonly object logSync = new object();

        public MacroController(IntPtr liveSplitWindow)
        {
            InitializeLog();
            hotkeyWindow = new HotkeyWindow(liveSplitWindow, delegate
            {
                Interlocked.Exchange(ref pendingHotkey, 1);
            });
            safetyLoop = new SafetyLoop(IsRunning, GetGameWindow);
        }

        public string DisplayText
        {
            get
            {
                lock (sync)
                {
                    if (running)
                        return activity;
                }

                GameMemoryState state = memory.GetResetState();
                string version = memory.VersionName;
                string game = memory.GameName;
                switch (state)
                {
                    case GameMemoryState.NoProcess: return "No Process";
                    case GameMemoryState.Initializing: return FormatVersion(game, version, "Initializing");
                    case GameMemoryState.MainMenu: return FormatVersion(game, version, "Main Menu");
                    case GameMemoryState.InGame: return FormatVersion(game, version, "Ready");
                    case GameMemoryState.Loading: return FormatVersion(game, version, "Loading");
                    case GameMemoryState.SkipCutscene: return FormatVersion(game, version, "Intro / Cinematic");
                    case GameMemoryState.InGamePauseMenuOpen: return FormatVersion(game, version, "Pause Menu Open");
                    case GameMemoryState.InGameCraftingMenuOpen: return FormatVersion(game, version, "Crafting Menu Open");
                    default: return FormatVersion(game, version, "Waiting");
                }
            }
        }

        public void Update(MacroConfiguration configuration)
        {
            memory.Update();
            lock (sync)
                latestConfiguration = Copy(configuration);

            ConfigureHotkey(configuration);
            UpdateSaveDeletion(configuration);
            if (Interlocked.Exchange(ref pendingHotkey, 0) != 0)
            {
                if (IsRunning())
                    Cancel();
                else
                    Start(Copy(configuration));
            }
        }

        public void SetHotkeyCaptureActive(bool active)
        {
            hotkeyCaptureActive = active;
            if (active)
            {
                hotkeyWindow.Unregister();
                registeredHotkey = 0;
                Interlocked.Exchange(ref pendingHotkey, 0);
            }
            else
            {
                waitForHotkeyRelease = true;
            }
        }

        public void Dispose()
        {
            Cancel();
            safetyLoop.Dispose();
            hotkeyWindow.Dispose();
            memory.Dispose();
        }

        private void Start(MacroConfiguration configuration)
        {
            lock (sync)
            {
                if (running)
                    return;
                running = true;
                repeatedResets = 0;
                cancellation = new CancellationTokenSource();
            }

            bool belowZero = memory.IsBelowZero;
            Log("Macro triggered. Game=" + (belowZero ? "Below Zero" : "Subnautica")
                + ", ExplosionReset=" + configuration.ExplosionReset
                + ", SpawnReset=" + configuration.SpawnReset
                + ", GameMode=" + configuration.GameMode + ".");
            if (belowZero && (configuration.ExplosionReset || configuration.SpawnReset))
                Log("Explosion and spawn reset conditions are Subnautica-only and were ignored for Below Zero.");

            Task operation = !belowZero && (configuration.ExplosionReset || configuration.SpawnReset)
                ? RunRepeatedResetAsync(configuration, cancellation.Token)
                : RunSingleResetAsync(configuration.GameMode, cancellation.Token);
            activeTask = CompleteOperationAsync(operation);
        }

        private async Task CompleteOperationAsync(Task operation)
        {
            try
            {
                await operation.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                SetActivity("Macro Canceled");
                Log("Macro canceled.");
            }
            catch (Exception exception)
            {
                SetActivity("Macro Error");
                Log("ERROR: " + exception);
            }
            finally
            {
                NativeInput.ReleaseAllInputs();
                lock (sync)
                {
                    running = false;
                    if (cancellation != null)
                    {
                        cancellation.Dispose();
                        cancellation = null;
                    }
                }
            }
        }

        private void Cancel()
        {
            lock (sync)
            {
                if (cancellation != null)
                {
                    cancellation.Cancel();
                    NativeInput.ReleaseAllInputs();
                }
            }
        }

        private async Task RunSingleResetAsync(
            ResetGameMode mode,
            CancellationToken token,
            bool logRoutine = true)
        {
            Process process;
            GameIdentity game;
            if (!memory.TryGetProcess(out process, out game))
                throw new InvalidOperationException("A supported Subnautica game is not running or its version is not initialized.");

            using (process)
            {
                var profile = MacroProfile.Create(game, mode);
                GameMemoryState state = memory.GetState();
                if (logRoutine)
                    Log("Reset started. Game=" + game.GameName + ", Version=" + game.VersionName
                        + ", Mode=" + mode + ", State=" + state + ".");

                if (state == GameMemoryState.Loading || state == GameMemoryState.SkipCutscene)
                {
                    SetActivity(state == GameMemoryState.Loading
                        ? "Loading - No Input"
                        : "Intro - No Input");
                    if (logRoutine)
                        Log("Reset ignored because the game is already in " + state + ".");
                    return;
                }

                // Capture BEFORE quitting: never select the newly created game save for deletion.
                MacroConfiguration deletionConfig;
                lock (sync) deletionConfig = Copy(latestConfiguration);
                string saveRoot = deletionConfig.HardcoreSaveDeleter
                    && deletionConfig.SaveDeletionTiming == SaveDeletionTiming.AfterResetCompletes
                    && IsInGameState(state)
                    ? SaveDeleter.GetSaveRoot(process) : null;
                string oldSave = saveRoot == null ? null : SaveDeleter.MostRecentMatching(saveRoot, deletionConfig.SaveDeletionGameMode);
                if (logRoutine && saveRoot != null)
                    Log(oldSave == null
                        ? "No matching previous save found for reset cleanup."
                        : "Previous save marked for post-reset deletion: " + oldSave);

                if (IsInGameState(state))
                {
                    SetActivity("Quitting to Main Menu");
                    await EnsurePauseMenuOpenAsync(process, state, token).ConfigureAwait(false);

                    await NativeInput.ClickAsync(process, profile.Quit, 20, token).ConfigureAwait(false);
                    bool? unsavedConfirmation = await WaitForQuitConfirmationAsync(500, token)
                        .ConfigureAwait(false);
                    if (!unsavedConfirmation.HasValue)
                        throw new InvalidOperationException("The active quit confirmation screen could not be read from game memory.");

                    Point confirmation = unsavedConfirmation.Value
                        ? profile.ConfirmQuitAgain
                        : profile.ConfirmQuit;
                    await NativeInput.ClickAsync(process, confirmation, 20, token).ConfigureAwait(false);

                    int quitTimeout = game.Build == SupportedBuild.BelowZero2019 ? 5000 : 1000;
                    if (!await WaitForQuitAcceptedAsync(quitTimeout, token).ConfigureAwait(false))
                        throw new InvalidOperationException("The selected quit confirmation was not accepted by the game.");

                }
                else if (state != GameMemoryState.MainMenu)
                {
                    throw new InvalidOperationException("The game is not in a safe reset state: " + state + ".");
                }

                SetActivity("Waiting for Main Menu");
                await WaitForMainMenuReadyAsync(token).ConfigureAwait(false);
                SetActivity("Starting " + FormatMode(mode));

                await NativeInput.ClickAsync(process, profile.Play, 10, token).ConfigureAwait(false);
                await Task.Delay(50, token).ConfigureAwait(false);
                if (profile.HasNewGame)
                {
                    await NativeInput.ClickAsync(process, profile.NewGame, 30, token).ConfigureAwait(false);
                    await Task.Delay(50, token).ConfigureAwait(false);
                }
                await NativeInput.ClickAsync(process, profile.GameMode, 20, token).ConfigureAwait(false);

                // Only after the final game-mode click returns successfully and cancellation is not requested.
                token.ThrowIfCancellationRequested();
                MacroConfiguration atCompletion;
                lock (sync) atCompletion = Copy(latestConfiguration);
                if (oldSave != null && atCompletion.HardcoreSaveDeleter
                    && atCompletion.SaveDeletionTiming == SaveDeletionTiming.AfterResetCompletes
                    && atCompletion.SaveDeletionGameMode == deletionConfig.SaveDeletionGameMode)
                {
                    try
                    {
                        if (SaveDeleter.Delete(saveRoot, oldSave, atCompletion.SaveDeletionGameMode))
                            Log("Deleted previous save after completed reset: " + oldSave);
                        else Log("Previous save not deleted (missing or no longer matches gamemode): " + oldSave);
                    }
                    catch (Exception error) { Log("Save deletion failed: " + error.Message); }
                }
                SetActivity("Reset Complete");
                if (logRoutine)
                    Log("Reset completed.");
            }
        }

        private async Task RunRepeatedResetAsync(
            MacroConfiguration configuration,
            CancellationToken token)
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();

                await Task.Delay(250, token).ConfigureAwait(false);
                GameMemoryState cycleStart = memory.GetState();
                bool resumeLoading = cycleStart == GameMemoryState.Loading;
                bool resumeIntro = cycleStart == GameMemoryState.SkipCutscene;
                if (!resumeLoading && !resumeIntro)
                {
                    await RunSingleResetAsync(configuration.GameMode, token, false).ConfigureAwait(false);
                }

                await Task.Delay(50, token).ConfigureAwait(false);

                if (!resumeIntro)
                {
                    SetActivity("Waiting for Intro");
                    await WaitForIntroReadyAsync(token).ConfigureAwait(false);
                }

                MacroConfiguration currentConfiguration;
                lock (sync)
                    currentConfiguration = Copy(latestConfiguration ?? configuration);

                bool accepted = true;
                string explosionStatus = null;
                string spawnStatus = null;
                var conditionLog = new List<string>();

                if (currentConfiguration.ExplosionReset)
                {
                    float explosionTime = await WaitForExplosionTimeAsync(token).ConfigureAwait(false);
                    float minimum;
                    float maximum;
                    GetExplosionRange(currentConfiguration, out minimum, out maximum);

                    explosionStatus = "Explosion " + FormatTime(explosionTime);
                    bool explosionAccepted = explosionTime >= minimum && explosionTime <= maximum;
                    conditionLog.Add("Explosion=" + explosionTime.ToString("F3")
                        + ", target=" + minimum.ToString("F3") + ".." + maximum.ToString("F3")
                        + " " + (explosionAccepted ? "PASS" : "FAIL"));
                    accepted = accepted && explosionAccepted;
                }

                if (currentConfiguration.SpawnReset)
                {
                    PointF spawn = await WaitForEscapePodSpawnAsync(token).ConfigureAwait(false);
                    float minimumX = Math.Min(currentConfiguration.SpawnMinimumX, currentConfiguration.SpawnMaximumX);
                    float maximumX = Math.Max(currentConfiguration.SpawnMinimumX, currentConfiguration.SpawnMaximumX);
                    float minimumZ = Math.Min(currentConfiguration.SpawnMinimumZ, currentConfiguration.SpawnMaximumZ);
                    float maximumZ = Math.Max(currentConfiguration.SpawnMinimumZ, currentConfiguration.SpawnMaximumZ);

                    spawnStatus = "Spawn " + FormatCoordinate(spawn.X, spawn.Y);
                    bool spawnAccepted = spawn.X >= minimumX && spawn.X <= maximumX
                        && spawn.Y >= minimumZ && spawn.Y <= maximumZ;
                    conditionLog.Add("Spawn X=" + spawn.X.ToString("F3")
                        + ", Z=" + spawn.Y.ToString("F3")
                        + ", target X=" + minimumX.ToString("F3") + ".." + maximumX.ToString("F3")
                        + ", Z=" + minimumZ.ToString("F3") + ".." + maximumZ.ToString("F3")
                        + " " + (spawnAccepted ? "PASS" : "FAIL"));
                    accepted = accepted && spawnAccepted;
                }

                SetActivity(FormatRepeatedStatus(explosionStatus, spawnStatus));
                Log("Attempt " + (repeatedResets + 1) + ": "
                    + string.Join("; ", conditionLog)
                    + " => " + (accepted ? "PASS" : "RESET") + ".");
                if (accepted)
                {
                    SetActivity("Good " + FormatRepeatedStatus(explosionStatus, spawnStatus));
                    Log("All enabled reset conditions passed after " + repeatedResets + " reset(s).");
                    return;
                }

                Process process;
                GameIdentity game;
                if (!memory.TryGetProcess(out process, out game))
                    throw new InvalidOperationException("The Subnautica process closed during the repeated reset.");

                using (process)
                {
                    SetActivity("Conditions Failed - Resetting");
                    int hold = game.IsLegacy ? 1050 : 1550;
                    await NativeInput.HoldEscapeAsync(process, hold, token).ConfigureAwait(false);
                }

                repeatedResets++;
            }
        }

        private async Task EnsurePauseMenuOpenAsync(
            Process process,
            GameMemoryState state,
            CancellationToken token)
        {
            if (state == GameMemoryState.InGameCraftingMenuOpen)
            {
                SetActivity("Closing Open Menu");
                await NativeInput.PressEscapeAsync(process, token).ConfigureAwait(false);
                if (!await WaitForStateAsync(GameMemoryState.InGame, 1000, token).ConfigureAwait(false))
                    throw new InvalidOperationException("The existing in-game menu did not close.");
                await Task.Delay(50, token).ConfigureAwait(false);
                state = GameMemoryState.InGame;
            }

            if (state == GameMemoryState.InGame)
            {
                SetActivity("Opening Pause Menu");
                await NativeInput.PressEscapeAsync(process, token).ConfigureAwait(false);
                if (!await WaitForStateAsync(
                    GameMemoryState.InGamePauseMenuOpen,
                    1000,
                    token).ConfigureAwait(false))
                {
                    throw new InvalidOperationException("The pause menu did not open.");
                }
                return;
            }

            if (state != GameMemoryState.InGamePauseMenuOpen)
                throw new InvalidOperationException("Cannot open the pause menu from state " + state + ".");

        }

        private async Task<bool> WaitForStateAsync(
            GameMemoryState expected,
            int timeoutMilliseconds,
            CancellationToken token)
        {
            var timeout = Stopwatch.StartNew();
            while (timeout.ElapsedMilliseconds < timeoutMilliseconds)
            {
                token.ThrowIfCancellationRequested();
                memory.Update();
                if (memory.GetState() == expected)
                    return true;
                await Task.Delay(15, token).ConfigureAwait(false);
            }

            return false;
        }

        private async Task<bool> WaitForQuitAcceptedAsync(
            int timeoutMilliseconds,
            CancellationToken token)
        {
            var timeout = Stopwatch.StartNew();
            while (timeout.ElapsedMilliseconds < timeoutMilliseconds)
            {
                token.ThrowIfCancellationRequested();
                memory.Update();

                bool quitStarted;
                if (memory.TryReadQuitStarted(out quitStarted) && quitStarted)
                    return true;

                GameMemoryState state = memory.GetState();
                if (state == GameMemoryState.Loading || state == GameMemoryState.MainMenu)
                    return true;

                IntPtr player;
                if (memory.TryReadLivePlayer(out player) && player == IntPtr.Zero)
                    return true;

                await Task.Delay(15, token).ConfigureAwait(false);
            }

            return false;
        }

        private async Task<bool?> WaitForQuitConfirmationAsync(
            int timeoutMilliseconds,
            CancellationToken token)
        {
            var timeout = Stopwatch.StartNew();
            while (timeout.ElapsedMilliseconds < timeoutMilliseconds)
            {
                token.ThrowIfCancellationRequested();
                memory.Update();

                bool unsavedWarning;
                if (memory.TryReadQuitConfirmation(out unsavedWarning))
                    return unsavedWarning;

                await Task.Delay(10, token).ConfigureAwait(false);
            }

            return null;
        }

        private async Task WaitForMainMenuReadyAsync(CancellationToken token)
        {
            var timeout = Stopwatch.StartNew();
            int stableSamples = 0;
            while (timeout.ElapsedMilliseconds < 15000)
            {
                token.ThrowIfCancellationRequested();
                memory.Update();
                bool ready;
                bool valid = memory.TryReadMainMenuReady(out ready) && ready;
                stableSamples = valid ? stableSamples + 1 : 0;
                if (stableSamples >= 2)
                    return;
                await Task.Delay(25, token).ConfigureAwait(false);
            }

            throw new TimeoutException("The main menu did not become ready in memory.");
        }

        private async Task WaitForIntroReadyAsync(CancellationToken token)
        {
            var timeout = Stopwatch.StartNew();
            bool sawLoading = false;
            while (timeout.ElapsedMilliseconds < 45000)
            {
                token.ThrowIfCancellationRequested();
                memory.Update();

                bool loading;
                if (memory.TryReadLoading(out loading) && loading)
                    sawLoading = true;

                bool ready;
                if (memory.TryReadIntroReady(out ready) && ready)
                {
                    return;
                }

                if (memory.GetState() == GameMemoryState.SkipCutscene)
                {
                    return;
                }
                await Task.Delay(25, token).ConfigureAwait(false);
            }

            throw new TimeoutException(
                "The intro continue prompt did not become ready in memory. LoadingObserved="
                + sawLoading + ".");
        }

        private async Task<float> WaitForExplosionTimeAsync(CancellationToken token)
        {
            var timeout = Stopwatch.StartNew();
            while (timeout.ElapsedMilliseconds < 10000)
            {
                token.ThrowIfCancellationRequested();
                float seconds;
                if (memory.TryReadExplosionTime(out seconds))
                    return seconds;
                await Task.Delay(25, token).ConfigureAwait(false);
            }

            throw new TimeoutException("The Aurora explosion timer could not be read from memory.");
        }

        private async Task<PointF> WaitForEscapePodSpawnAsync(CancellationToken token)
        {
            var timeout = Stopwatch.StartNew();
            while (timeout.ElapsedMilliseconds < 10000)
            {
                token.ThrowIfCancellationRequested();
                float x;
                float z;
                if (memory.TryReadEscapePodSpawn(out x, out z))
                    return new PointF(x, z);
                await Task.Delay(25, token).ConfigureAwait(false);
            }

            throw new TimeoutException("The lifepod spawn coordinates could not be read from memory.");
        }

        private bool IsRunning()
        {
            lock (sync)
                return running;
        }

        private static bool IsInGameState(GameMemoryState state)
        {
            return state == GameMemoryState.InGame
                || state == GameMemoryState.InGamePauseMenuOpen
                || state == GameMemoryState.InGameCraftingMenuOpen;
        }

        private IntPtr GetGameWindow()
        {
            Process process;
            GameIdentity game;
            if (!memory.TryGetProcess(out process, out game))
                return IntPtr.Zero;

            using (process)
                return process.MainWindowHandle;
        }

        private void SetActivity(string value)
        {
            lock (sync)
                activity = value + (repeatedResets > 0 ? " (" + repeatedResets + ")" : string.Empty);
        }

        private static MacroConfiguration Copy(MacroConfiguration value)
        {
            return new MacroConfiguration
            {
                Enabled = value.Enabled,
                HardcoreSaveDeleter = value.HardcoreSaveDeleter,
                SaveDeletionGameMode = value.SaveDeletionGameMode,
                SaveDeletionTiming = value.SaveDeletionTiming,
                Hotkey = value.Hotkey,
                GameMode = value.GameMode,
                ExplosionReset = value.ExplosionReset,
                ExplosionPreset = value.ExplosionPreset,
                CustomMinimumSeconds = value.CustomMinimumSeconds,
                CustomMaximumSeconds = value.CustomMaximumSeconds,
                SpawnReset = value.SpawnReset,
                SpawnMinimumX = value.SpawnMinimumX,
                SpawnMinimumZ = value.SpawnMinimumZ,
                SpawnMaximumX = value.SpawnMaximumX,
                SpawnMaximumZ = value.SpawnMaximumZ
            };
        }

        private void UpdateSaveDeletion(MacroConfiguration config)
        {
            bool auto = config.HardcoreSaveDeleter && config.SaveDeletionTiming == SaveDeletionTiming.AutomaticallyDeleteAllSaves;
            if (!auto)
            {
                lock (saveSync)
                {
                    if (autoDeletionPreviouslyEnabled) Log("Automatic save deletion disabled.");
                    autoDeletionPreviouslyEnabled = false;
                    lastSaveMonitorIssue = null;
                }
                return;
            }
            if (DateTime.UtcNow < nextSaveScanUtc || Interlocked.CompareExchange(ref scanInProgress, 1, 0) != 0) return;
            nextSaveScanUtc = DateTime.UtcNow.AddSeconds(5);
            // Read and delete on a worker, never on the LiveSplit UI thread.
            Task.Run(() =>
            {
                try
                {
                    MacroConfiguration current;
                    lock (sync) current = Copy(latestConfiguration);
                    if (!current.HardcoreSaveDeleter || current.SaveDeletionTiming != SaveDeletionTiming.AutomaticallyDeleteAllSaves) return;
                    lock (saveSync)
                    {
                        if (!autoDeletionPreviouslyEnabled)
                        {
                            autoDeletionPreviouslyEnabled = true;
                            Log("Automatic save deletion enabled; scanning ALL existing and future matching slots every 5 seconds. Gamemode=" + current.SaveDeletionGameMode + ".");
                        }
                    }
                    Process process;
                    GameIdentity game;
                    if (!memory.TryGetProcess(out process, out game))
                    {
                        ReportSaveMonitorIssue("Supported game process not available.");
                        return;
                    }
                    string root;
                    using (process) root = SaveDeleter.GetSaveRoot(process);
                    if (root == null)
                    {
                        ReportSaveMonitorIssue("SavedGames folder not found for the running game.");
                        return;
                    }
                    ReportSaveMonitorIssue(null);
                    // Always scan every eligible slot; never skip pre-existing saves or previously
                    // observed slots whose gameinfo.json became available after an earlier scan.
                    foreach (string slot in SaveDeleter.ListSlots(root).Keys)
                    {
                        MacroConfiguration latest;
                        lock (sync) latest = Copy(latestConfiguration);
                        if (!latest.HardcoreSaveDeleter || latest.SaveDeletionTiming != SaveDeletionTiming.AutomaticallyDeleteAllSaves) break;
                        try
                        {
                            if (SaveDeleter.Delete(root, slot, latest.SaveDeletionGameMode))
                                Log("Deleted save [" + latest.SaveDeletionGameMode + "]: " + slot);
                        }
                        catch (Exception error)
                        {
                            ReportSaveMonitorIssue("Unable to delete " + slot + ": " + error.Message);
                        }
                    }
                }
                catch (Exception error) { ReportSaveMonitorIssue("Save monitor error: " + error.Message); }
                finally { Interlocked.Exchange(ref scanInProgress, 0); }
            });
        }

        // Log only changes in monitoring failures, not the same warning every scan.
        private void ReportSaveMonitorIssue(string issue)
        {
            lock (saveSync)
            {
                if (string.Equals(issue, lastSaveMonitorIssue, StringComparison.Ordinal)) return;
                if (issue != null) Log("Save monitor: " + issue);
                else if (lastSaveMonitorIssue != null) Log("Save monitor recovered.");
                lastSaveMonitorIssue = issue;
            }
        }

        private static void GetExplosionRange(MacroConfiguration configuration, out float minimum, out float maximum)
        {
            switch (configuration.ExplosionPreset)
            {
                case ExplosionPreset.Minutes46To46_30: minimum = 2760f; maximum = 2790f; return;
                case ExplosionPreset.Minutes46To47: minimum = 2760f; maximum = 2820f; return;
                case ExplosionPreset.Minutes46To48: minimum = 2760f; maximum = 2880f; return;
                case ExplosionPreset.Minutes46To50: minimum = 2760f; maximum = 3000f; return;
                case ExplosionPreset.UnderOneHour: minimum = 0f; maximum = 3600f; return;
                case ExplosionPreset.OverOneHour: minimum = 3600f; maximum = float.MaxValue; return;
                default:
                    minimum = Math.Max(0, configuration.CustomMinimumSeconds);
                    maximum = Math.Max(minimum, configuration.CustomMaximumSeconds);
                    return;
            }
        }

        private static string FormatVersion(string game, string version, string status)
        {
            if (string.IsNullOrEmpty(game))
                return status;
            return string.IsNullOrEmpty(version)
                ? game + " - " + status
                : game + " " + version + " - " + status;
        }

        private static string FormatMode(ResetGameMode mode)
        {
            switch (mode)
            {
                case ResetGameMode.FilteredSeedSurvival: return "Survival (Filtered Seed)";
                case ResetGameMode.FilteredSeedHardcore: return "Hardcore (Filtered Seed)";
                case ResetGameMode.FilteredSeedCreative: return "Creative (Filtered Seed)";
                case ResetGameMode.EndSegmentPractice: return "End Segment (Practice Mod)";
                default: return mode.ToString().Replace("Rng", "RNG ");
            }
        }

        private static string FormatTime(float seconds)
        {
            TimeSpan time = TimeSpan.FromSeconds(seconds);
            return ((int)time.TotalMinutes).ToString("00") + ":" + time.Seconds.ToString("00")
                + "." + time.Milliseconds.ToString("000");
        }

        private static string FormatCoordinate(float x, float z)
        {
            return "X " + x.ToString("0.###", CultureInfo.InvariantCulture)
                + ", Z " + z.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string FormatRepeatedStatus(string explosionStatus, string spawnStatus)
        {
            if (!string.IsNullOrEmpty(explosionStatus)
                && !string.IsNullOrEmpty(spawnStatus))
            {
                return explosionStatus + " | " + spawnStatus;
            }

            return !string.IsNullOrEmpty(explosionStatus)
                ? explosionStatus
                : spawnStatus ?? "Reset Conditions";
        }

        private static void Log(string message)
        {
            try
            {
                lock (logSync)
                {
                    File.AppendAllText(
                        GetLogPath(),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " | [Subnautica Macro] " + message + Environment.NewLine);
                }
            }
            catch { /* Never crash the macro due to file logging. */ }
        }

        private static void InitializeLog()
        {
            try
            {
                lock (logSync)
                {
                    File.WriteAllText(
                        GetLogPath(),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")
                            + " | [Subnautica Macro] Session started. Component version "
                            + typeof(MacroController).Assembly.GetName().Version
                            + "."
                            + Environment.NewLine);
                }
            }
            catch { /* Never prevent the component from loading due to logging. */ }
        }

        private static string GetLogPath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_SubnauticaMarco.log");
        }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int virtualKey);

        private void ConfigureHotkey(MacroConfiguration configuration)
        {
            if (hotkeyCaptureActive || !configuration.Enabled || configuration.Hotkey <= 0)
            {
                if (registeredHotkey != 0)
                {
                    hotkeyWindow.Unregister();
                    registeredHotkey = 0;
                }
                return;
            }

            if (waitForHotkeyRelease)
            {
                if (IsHotkeyDown(configuration.Hotkey))
                    return;
                waitForHotkeyRelease = false;
            }

            if (registeredHotkey == configuration.Hotkey)
                return;

            hotkeyWindow.Unregister();
            registeredHotkey = hotkeyWindow.Register(configuration.Hotkey)
                ? configuration.Hotkey
                : 0;
        }

        private static bool IsHotkeyDown(int hotkey)
        {
            Keys keys = (Keys)hotkey;
            int keyCode = (int)(keys & Keys.KeyCode);
            if (keyCode != 0 && (GetAsyncKeyState(keyCode) & 0x8000) != 0)
                return true;

            Keys modifiers = keys & Keys.Modifiers;
            return (modifiers.HasFlag(Keys.Control) && (GetAsyncKeyState((int)Keys.ControlKey) & 0x8000) != 0)
                || (modifiers.HasFlag(Keys.Shift) && (GetAsyncKeyState((int)Keys.ShiftKey) & 0x8000) != 0)
                || (modifiers.HasFlag(Keys.Alt) && (GetAsyncKeyState((int)Keys.Menu) & 0x8000) != 0);
        }

        private sealed class HotkeyWindow : System.Windows.Forms.NativeWindow, IDisposable
        {
            private const int HotkeyId = 0x534D;
            private const int HotkeyMessage = 0x0312;
            private readonly Action pressed;
            private bool registered;

            public HotkeyWindow(IntPtr window, Action pressed)
            {
                this.pressed = pressed;
                AssignHandle(window);
            }

            public bool Register(int virtualKey)
            {
                Unregister();
                Keys keys = (Keys)virtualKey;
                uint modifiers = 0;
                if (keys.HasFlag(Keys.Alt))
                    modifiers |= 0x0001;
                if (keys.HasFlag(Keys.Control))
                    modifiers |= 0x0002;
                if (keys.HasFlag(Keys.Shift))
                    modifiers |= 0x0004;

                registered = RegisterHotKey(
                    Handle,
                    HotkeyId,
                    modifiers,
                    (uint)(keys & Keys.KeyCode));
                return registered;
            }

            public void Unregister()
            {
                if (!registered)
                    return;
                UnregisterHotKey(Handle, HotkeyId);
                registered = false;
            }

            public void Dispose()
            {
                Unregister();
                ReleaseHandle();
            }

            protected override void WndProc(ref System.Windows.Forms.Message message)
            {
                if (message.Msg == HotkeyMessage && message.WParam.ToInt32() == HotkeyId)
                    pressed();
                base.WndProc(ref message);
            }

            [DllImport("user32.dll", SetLastError = true)]
            private static extern bool RegisterHotKey(
                IntPtr window,
                int id,
                uint modifiers,
                uint virtualKey);

            [DllImport("user32.dll", SetLastError = true)]
            private static extern bool UnregisterHotKey(IntPtr window, int id);
        }
    }
}
