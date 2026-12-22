using LiveSplit.Model;
using LiveSplit.SubnauticaTracker.Tracking;
using LiveSplit.UI;
using LiveSplit.UI.Components;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using System.Xml;

namespace LiveSplit.SubnauticaTracker
{
    public sealed class Component : IComponent, IDisposable
    {
        private const float DefaultRowHeight = 23f;
        private const float MinimumRowHeight = 21f;
        private const float DefaultHorizontalWidth = 220f;

        private readonly SimpleLabel[] rowLabels;
        private readonly BulbTimerRenderer[] bulbTimerRenderers;
        private readonly GraphicsCache cache;
        private readonly TrackerService tracker;

        public Settings Settings { get; }

        public string ComponentName => "Subnautica Tracker";
        public float HorizontalWidth => DefaultHorizontalWidth;
        public float MinimumHeight => GetPreferredHeight(MinimumRowHeight);
        public float VerticalHeight => GetPreferredHeight(DefaultRowHeight);
        public float MinimumWidth => 20f;
        public float PaddingTop => 0f;
        public float PaddingBottom => 0f;
        public float PaddingLeft => 7f;
        public float PaddingRight => 7f;
        public IDictionary<string, Action> ContextMenuControls => null;

        public Component(LiveSplitState state)
        {
            Settings = new Settings();
            rowLabels = new SimpleLabel[Settings.MaximumRows];
            bulbTimerRenderers = new BulbTimerRenderer[Settings.MaximumRows];
            for (int i = 0; i < rowLabels.Length; i++)
            {
                rowLabels[i] = new SimpleLabel
                {
                    HorizontalAlignment = StringAlignment.Center,
                    VerticalAlignment = StringAlignment.Center
                };
                bulbTimerRenderers[i] = new BulbTimerRenderer();
            }

            cache = new GraphicsCache();
            tracker = new TrackerService();
            Settings.LogMissingRequested += LogMissingReport;
            Settings.ShowMissingRequested += ShowMissingReport;
        }

        public void Dispose()
        {
            Settings.LogMissingRequested -= LogMissingReport;
            Settings.ShowMissingRequested -= ShowMissingReport;
            tracker.Dispose();
            foreach (BulbTimerRenderer renderer in bulbTimerRenderers)
                renderer.Dispose();
            Settings.Dispose();
        }

        private void LogMissingReport(object sender, EventArgs e)
        {
            string path;
            string error;
            if (!tracker.TryWriteMissingReport(
                Settings.UsesCategory(TrackerRowCategory.Pdas),
                out path,
                out error))
            {
                if (!string.IsNullOrWhiteSpace(error))
                {
                    MessageBox.Show(
                        Settings.FindForm(),
                        "Could not write the missing-items log:\n\n" + error,
                        ComponentName,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }

        private void ShowMissingReport(object sender, EventArgs e)
        {
            string path = TrackerService.MissingReportPath;
            if (!File.Exists(path))
            {
                ShowMissingReportPath(
                    "No missing-items log has been created yet.\n\nLog path:\n\n" + path);
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                return;
            }
            catch
            {
            }

            try
            {
                Process.Start("notepad.exe", "\"" + path + "\"");
                return;
            }
            catch
            {
            }

            ShowMissingReportPath("The missing-items log is located at:\n\n" + path);
        }

        private void ShowMissingReportPath(string message)
        {
            MessageBox.Show(
                Settings.FindForm(),
                message,
                ComponentName,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        public void DrawHorizontal(Graphics graphics, LiveSplitState state, float height, Region clipRegion)
        {
            DrawGeneral(graphics, state, HorizontalWidth, height);
        }

        public void DrawVertical(Graphics graphics, LiveSplitState state, float width, Region clipRegion)
        {
            DrawGeneral(graphics, state, width, VerticalHeight);
        }

        public XmlNode GetSettings(XmlDocument document) => Settings.GetSettings(document);

        public Control GetSettingsControl(LayoutMode mode) => Settings;

        public void SetSettings(XmlNode settings)
        {
            Settings.SetSettings(settings);
        }

        public void Update(
            IInvalidator invalidator,
            LiveSplitState state,
            float width,
            float height,
            LayoutMode mode)
        {
            cache.Restart();
            cache["Settings"] = Settings.GetSettingsHashCode();
            cache["TextFont"] = state.LayoutSettings.TextFont;
            cache["DropShadows"] = state.LayoutSettings.DropShadows;

            TrackerSnapshot snapshot = tracker.Snapshot;
            cache["TrackerState"] = (int)snapshot.State;
            cache["SaveSlot"] = snapshot.SaveSlot;
            cache["Version"] = snapshot.Version;
            cache["Blueprints"] = CountHash(snapshot.Blueprints);
            cache["Databanks"] = CountHash(snapshot.Databanks);
            cache["Pdas"] = CountHash(snapshot.Pdas);
            cache["Achievements"] = CountHash(snapshot.Achievements);
            cache["Damage"] = DamageHash(snapshot.Damage);
            cache["ExplosionTime"] = snapshot.ExplosionTime.Available
                ? snapshot.ExplosionTime.Time.GetHashCode()
                : 0;

            BulbTimerSnapshot bulbTimer = tracker.BulbTimer;
            cache["BulbState"] = (int)bulbTimer.State;
            cache["BulbTime"] = GetBulbTimerHash(bulbTimer);
            for (int i = 0; i < Settings.RowCount; i++)
            {
                TrackerRowSettings row = Settings.GetRowSettings(i);
                if (row.Category != TrackerRowCategory.BulbZoneTimer)
                    continue;

                BulbTimerRenderer renderer = bulbTimerRenderers[i];
                renderer.Configure(row, bulbTimer);
                renderer.Settings.TimerHeight = row.TimerHeight;
                renderer.Update(null, state, width, row.TimerHeight, mode);
            }

            if (invalidator != null && cache.HasChanged)
                invalidator.Invalidate(0f, 0f, width, height);
        }

        private void DrawGeneral(Graphics graphics, LiveSplitState state, float width, float height)
        {
            if (width <= 0f || height <= 0f)
                return;

            DrawBackground(graphics, width, height);

            int count = Settings.RowCount;
            float preferredHeight = GetPreferredHeight(DefaultRowHeight);
            float heightScale = preferredHeight > 0f ? height / preferredHeight : 1f;
            TrackerSnapshot snapshot = tracker.Snapshot;
            BulbTimerSnapshot bulbTimer = tracker.BulbTimer;
            float rowY = 0f;

            for (int i = 0; i < count; i++)
            {
                TrackerRowSettings rowSettings = Settings.GetRowSettings(i);
                float desiredRowHeight = rowSettings.Category == TrackerRowCategory.BulbZoneTimer
                    ? Math.Max(20f, rowSettings.TimerHeight)
                    : DefaultRowHeight;
                float rowHeight = desiredRowHeight * heightScale;

                if (rowSettings.Category == TrackerRowCategory.BulbZoneTimer
                    && snapshot.State == TrackerState.Tracking)
                {
                    DrawBulbTimer(
                        graphics,
                        state,
                        i,
                        rowSettings,
                        bulbTimer,
                        width,
                        rowY,
                        rowHeight);
                    rowY += rowHeight;
                    continue;
                }

                SimpleLabel label = rowLabels[i];
                label.Text = FormatRowText(
                    i,
                    rowSettings,
                    snapshot,
                    graphics,
                    state.LayoutSettings.TextFont,
                    Math.Max(0f, width - PaddingLeft - PaddingRight));
                label.Font = state.LayoutSettings.TextFont;
                label.ForeColor = rowSettings.TextColor;
                label.OutlineColor = state.LayoutSettings.TextOutlineColor;
                label.ShadowColor = state.LayoutSettings.ShadowsColor;
                label.HasShadow = state.LayoutSettings.DropShadows;
                label.HorizontalAlignment = GetTextAlignment(rowSettings.TextCentering);
                label.VerticalAlignment = StringAlignment.Center;
                label.X = PaddingLeft;
                label.Y = rowY;
                label.Width = Math.Max(0f, width - PaddingLeft - PaddingRight);
                label.Height = rowHeight;
                label.Draw(graphics);
                rowY += rowHeight;
            }
        }

        private void DrawBulbTimer(
            Graphics graphics,
            LiveSplitState state,
            int rowIndex,
            TrackerRowSettings rowSettings,
            BulbTimerSnapshot bulbTimer,
            float width,
            float y,
            float height)
        {
            BulbTimerRenderer renderer = bulbTimerRenderers[rowIndex];
            renderer.Configure(rowSettings, bulbTimer);
            renderer.Settings.TimerHeight = height;
            renderer.Update(null, state, width, height, LayoutMode.Vertical);

            if (string.IsNullOrEmpty(renderer.StatusText))
            {
                GraphicsState graphicsState = graphics.Save();
                graphics.TranslateTransform(0f, y);
                renderer.DrawVertical(graphics, state, width, null);
                graphics.Restore(graphicsState);
                return;
            }

            SimpleLabel label = rowLabels[rowIndex];
            label.Text = renderer.StatusText;
            label.Font = state.LayoutSettings.TextFont;
            label.ForeColor = rowSettings.TimerColor;
            label.OutlineColor = state.LayoutSettings.TextOutlineColor;
            label.ShadowColor = state.LayoutSettings.ShadowsColor;
            label.HasShadow = state.LayoutSettings.DropShadows;
            label.HorizontalAlignment = rowSettings.TimerCenter
                ? StringAlignment.Center
                : StringAlignment.Far;
            label.VerticalAlignment = StringAlignment.Center;
            label.X = PaddingLeft;
            label.Y = y;
            label.Width = Math.Max(0f, width - PaddingLeft - PaddingRight);
            label.Height = height;
            label.Draw(graphics);
        }

        private float GetPreferredHeight(float normalRowHeight)
        {
            float height = 0f;
            for (int i = 0; i < Settings.RowCount; i++)
            {
                TrackerRowSettings row = Settings.GetRowSettings(i);
                height += row.Category == TrackerRowCategory.BulbZoneTimer
                    ? Math.Max(20f, row.TimerHeight)
                    : normalRowHeight;
            }
            return height;
        }

        private static long GetBulbTimerHash(BulbTimerSnapshot bulbTimer)
        {
            return bulbTimer.State == BulbTimerState.Running
                ? bulbTimer.Elapsed.Ticks / TimeSpan.TicksPerMillisecond
                : 0L;
        }

        private static int CountHash(TrackerCount count)
        {
            unchecked
            {
                int hash = count.Available ? 1 : 0;
                hash = (hash * 397) ^ count.Unlocked;
                return (hash * 397) ^ count.Total;
            }
        }

        private static int DamageHash(DamageStats damage)
        {
            unchecked
            {
                int hash = damage.Available ? 1 : 0;
                hash = (hash * 397) ^ damage.Hits;
                hash = (hash * 397) ^ damage.TotalDamage.GetHashCode();
                hash = (hash * 397) ^ damage.IntroHits;
                return (hash * 397) ^ damage.IntroDamage.GetHashCode();
            }
        }

        private static string FormatRowText(
            int rowIndex,
            TrackerRowSettings rowSettings,
            TrackerSnapshot snapshot,
            Graphics graphics,
            Font font,
            float availableWidth)
        {
            if (snapshot.State == TrackerState.WaitingForGame)
                return rowIndex == 0 ? "No Process" : string.Empty;

            if (snapshot.State == TrackerState.Initializing)
            {
                return rowIndex == 0
                    ? FormatStatus(snapshot.Version, "Initializing")
                    : string.Empty;
            }

            if (snapshot.State == TrackerState.MainMenu)
            {
                return rowIndex == 0
                    ? FormatStatus(snapshot.Version, "No Save")
                    : string.Empty;
            }

            if (snapshot.State == TrackerState.Error)
            {
                return rowIndex == 0
                    ? FormatStatus(snapshot.Version, "Tracker Error")
                    : string.Empty;
            }

            if (rowSettings.Category == TrackerRowCategory.DamageTaken)
            {
                return FormatDamage(
                    rowSettings.DisplayValue,
                    snapshot.Damage,
                    rowSettings.ExcludeIntroDamage,
                    graphics,
                    font,
                    availableWidth);
            }

            if (rowSettings.Category == TrackerRowCategory.ExplosionTime)
            {
                if (!snapshot.ExplosionTime.Supported)
                    return "Not Supported";

                string time = snapshot.ExplosionTime.Available
                    ? snapshot.ExplosionTime.Time.ToString(@"h\:mm\:ss")
                    : "-:--:--";
                return FirstFittingText(
                    graphics,
                    font,
                    availableWidth,
                    "Explosion Time:  " + time,
                    "Explosion:  " + time);
            }

            if (rowSettings.Category == TrackerRowCategory.BlueprintsAndDatabanks)
            {
                string combinedFull;
                string combinedCompact;
                if (rowSettings.DisplayValue == TrackerDisplayValue.Percentage)
                {
                    combinedFull = FormatPercentage("Blueprints", snapshot.Blueprints)
                        + " | "
                        + FormatPercentage("Databanks", snapshot.Databanks);
                    combinedCompact = FormatPercentage("BP's", snapshot.Blueprints)
                        + " | "
                        + FormatPercentage("DB's", snapshot.Databanks);
                }
                else
                {
                    combinedFull = FormatCount("Blueprints", snapshot.Blueprints)
                        + " | "
                        + FormatCount("Databanks", snapshot.Databanks);
                    combinedCompact = FormatCount("BP's", snapshot.Blueprints)
                        + " | "
                        + FormatCount("DB's", snapshot.Databanks);
                }

                if (graphics == null || font == null || graphics.MeasureString(combinedFull, font).Width <= availableWidth)
                    return combinedFull;
                return combinedCompact;
            }

            TrackerCount count;
            string fullName;
            string compactName;
            switch (rowSettings.Category)
            {
                case TrackerRowCategory.Completion:
                    count = CombineCounts(
                        snapshot.Blueprints,
                        snapshot.Databanks,
                        snapshot.Achievements);
                    fullName = "Completion";
                    compactName = "C";
                    break;

                case TrackerRowCategory.Blueprints:
                    count = snapshot.Blueprints;
                    fullName = "Blueprints";
                    compactName = "BP's";
                    break;

                case TrackerRowCategory.Databanks:
                    count = snapshot.Databanks;
                    fullName = "Databanks";
                    compactName = "DB's";
                    break;

                case TrackerRowCategory.Pdas:
                    count = snapshot.Pdas;
                    fullName = "PDA's";
                    compactName = "PDA";
                    break;

                case TrackerRowCategory.Achievements:
                    count = snapshot.Achievements;
                    fullName = "Achievements";
                    compactName = "A's";
                    break;

                default:
                    return string.Empty;
            }

            string full;
            string compact;
            if (rowSettings.DisplayValue == TrackerDisplayValue.Percentage)
            {
                int percentage = GetPercentage(count);
                string value = percentage >= 0 ? percentage + "%" : "-%";
                bool valueFirst = rowSettings.Category == TrackerRowCategory.Completion;
                full = valueFirst ? value + " " + fullName : fullName + " " + value;
                compact = valueFirst ? value + " " + compactName : compactName + " " + value;
            }
            else
            {
                full = FormatCount(fullName, count);
                compact = FormatCount(compactName, count);
            }

            if (graphics == null || font == null || graphics.MeasureString(full, font).Width <= availableWidth)
                return full;
            return compact;
        }

        private static string FormatDamage(
            TrackerDisplayValue displayValue,
            DamageStats damage,
            bool excludeIntroDamage,
            Graphics graphics,
            Font font,
            float availableWidth)
        {
            if (!damage.Available)
                return displayValue == TrackerDisplayValue.HitsTaken ? "Hits -" : "Damage -";

            int hits = Math.Max(
                0,
                damage.Hits - (excludeIntroDamage ? damage.IntroHits : 0));
            double totalDamage = Math.Max(
                0d,
                damage.TotalDamage - (excludeIntroDamage ? damage.IntroDamage : 0d));

            if (displayValue == TrackerDisplayValue.HitsTaken)
            {
                if (hits <= 0)
                    return "Hitless";
                return hits == 1 ? "1 Hit" : hits + " Hits";
            }

            if (totalDamage <= 0.0001d)
            {
                return FirstFittingText(
                    graphics,
                    font,
                    availableWidth,
                    "No Damage Taken",
                    "No Damage",
                    "No Dmg");
            }

            string value = Math.Floor(totalDamage).ToString("0");
            return FirstFittingText(
                graphics,
                font,
                availableWidth,
                "Damage " + value,
                "Dmg " + value);
        }

        private static string FirstFittingText(
            Graphics graphics,
            Font font,
            float availableWidth,
            params string[] choices)
        {
            if (choices == null || choices.Length == 0)
                return string.Empty;

            if (graphics == null || font == null)
                return choices[0];

            foreach (string choice in choices)
            {
                if (graphics.MeasureString(choice, font).Width <= availableWidth)
                    return choice;
            }

            return choices[choices.Length - 1];
        }

        private static string FormatStatus(string version, string status)
        {
            if (string.IsNullOrWhiteSpace(version))
                return status;

            string game = version.StartsWith("Below Zero", StringComparison.Ordinal)
                ? "Subnautica: " + version
                : "Subnautica " + version;
            return game + " - " + status;
        }

        private static TrackerCount CombineCounts(params TrackerCount[] groups)
        {
            int unlocked = 0;
            int total = 0;
            foreach (TrackerCount group in groups)
            {
                if (!group.Available || group.Total <= 0)
                    return TrackerCount.Unknown;

                unlocked += Math.Max(0, Math.Min(group.Unlocked, group.Total));
                total += group.Total;
            }

            return total > 0
                ? new TrackerCount(true, unlocked, total)
                : TrackerCount.Unknown;
        }

        private static int GetPercentage(TrackerCount count)
        {
            if (!count.Available || count.Total <= 0)
                return -1;

            int unlocked = Math.Max(0, Math.Min(count.Unlocked, count.Total));
            return unlocked >= count.Total
                ? 100
                : (int)Math.Floor(unlocked * 100d / count.Total);
        }

        private static string FormatCount(string name, TrackerCount count)
        {
            return count.Available
                ? $"{name} {count.Unlocked}/{count.Total}"
                : $"{name} -/-";
        }

        private static string FormatPercentage(string name, TrackerCount count)
        {
            int percentage = GetPercentage(count);
            return name + " " + (percentage >= 0 ? percentage + "%" : "-%");
        }

        private static StringAlignment GetTextAlignment(TrackerTextCentering centering)
        {
            switch (centering)
            {
                case TrackerTextCentering.Left:
                    return StringAlignment.Near;
                case TrackerTextCentering.Right:
                    return StringAlignment.Far;
                default:
                    return StringAlignment.Center;
            }
        }

        private void DrawBackground(Graphics graphics, float width, float height)
        {
            if (Settings.BackgroundColor.A == 0
                && (Settings.BackgroundGradient == GradientType.Plain
                    || Settings.BackgroundColor2.A == 0))
            {
                return;
            }

            PointF endPoint = Settings.BackgroundGradient == GradientType.Horizontal
                ? new PointF(width, 0f)
                : new PointF(0f, height);
            Color endColor = Settings.BackgroundGradient == GradientType.Plain
                ? Settings.BackgroundColor
                : Settings.BackgroundColor2;

            using (var brush = new LinearGradientBrush(
                new PointF(0f, 0f),
                endPoint,
                Settings.BackgroundColor,
                endColor))
            {
                graphics.FillRectangle(brush, 0f, 0f, width, height);
            }
        }
    }
}
