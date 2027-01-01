#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Klocman.Binding.Settings;
using Klocman.Forms.Tools;
using ModelList;

namespace BulkCrapUninstaller.Functions.Tools
{
    internal sealed class SettingTools
    {
        private readonly MainWindow _mainWindow;
        private sealed record Layout(FormWindowState State, Size Size, Point Location, ColumnLayout Columns);
        private Layout? _fallback;

        public SettingTools(SettingBinder<Settings> settingSet, MainWindow mainWindow)
        {
            Selected = settingSet;
            _mainWindow = mainWindow;
        }

        public SettingBinder<Settings> Selected { get; }

        public void LoadSettings()
        {
            var firstRun = Selected.Settings.MiscFirstRun;
            RememberInitialLayout();
            if (firstRun || _fallback != null) return;

            RestoreWindow(_mainWindow, Selected.Settings, Screen.AllScreens.Select(s => s.WorkingArea));
            _mainWindow.uninstallerObjectListView.RestoreState(Selected.Settings.UninstallerListViewState);
        }

        // Startup configures the sort column and Windows places the form after LoadSettings.
        // Neither those defaults nor the first inventory refresh constitute a layout edit.
        internal void RememberInitialLayout()
        {
            _fallback = PortableSettingsProvider.IsFallback(Selected.Settings.PropertyValues[nameof(Settings.WindowSize)])
                ? new Layout(_mainWindow.WindowState, _mainWindow.Size, _mainWindow.Location,
                    _mainWindow.uninstallerObjectListView.CaptureLayout())
                : null;
        }

        internal static void RestoreWindow(Form window, Settings settings, IEnumerable<Rectangle> workAreas)
        {
            var size = settings.WindowSize;
            if (settings.MiscFirstRun || size.Width <= 0 || size.Height <= 0 ||
                size.Width < window.MinimumSize.Width || size.Height < window.MinimumSize.Height) return;

            window.Size = size;
            // Leave placement to Windows if no screen includes a usable drag area.
            // The window body or just the caption buttons may still be visible.
            var target = new Rectangle(settings.WindowPosition, size);
            var titleLeft = (long)target.Left + SystemInformation.SmallIconSize.Width;
            var titleRight = (long)target.Left + size.Width - SystemInformation.CaptionButtonSize.Width * 3;
            var dragWidth = window.LogicalToDeviceUnits(64);
            if (workAreas.Any(area => area.Top <= target.Top &&
                (long)target.Top + SystemInformation.CaptionHeight <= area.Bottom &&
                Math.Min(titleRight, area.Right) - Math.Max(titleLeft, area.Left) >= dragWidth))
            {
                window.StartPosition = FormStartPosition.Manual;
                window.Location = target.Location;
            }
            if (settings.WindowState is FormWindowState.Normal or FormWindowState.Maximized)
                window.WindowState = settings.WindowState;
        }

        public void ResetSettingsDialog()
        {
            if (MessageBoxes.ResetSettingsConfirmation() == MessageBoxes.PressedButton.Yes)
                _mainWindow.ExitGuard.Restart(resetSettings: true);
        }

        public void SaveSettings()
        {
            try
            {
                _mainWindow.ExitGuard.PersistSettings(SaveCurrentSettings, () => File.Delete(Program.ConfigFileFullname));
            }
            catch (Exception ex) when (Klocman.ExternalFailure.Access(ex) || ex is System.Xml.XmlException or ArgumentException or System.Configuration.ConfigurationErrorsException)
            {
                PremadeDialogs.GenericError(new IOException(Localisable.Error_SaveSettingsFailed, ex));
            }
        }

        private void SaveCurrentSettings()
        {
            var settings = Selected.Settings;
            var list = _mainWindow.uninstallerObjectListView;
            if (_fallback?.State != _mainWindow.WindowState)
                PortableSettingsProvider.SetEditedValue(settings, nameof(Settings.WindowState), _mainWindow.WindowState);
            if (_mainWindow.WindowState == FormWindowState.Normal)
            {
                if (_fallback?.Size != _mainWindow.Size)
                    PortableSettingsProvider.SetEditedValue(settings, nameof(Settings.WindowSize), _mainWindow.Size);
                if (_fallback?.Location != _mainWindow.Location)
                    PortableSettingsProvider.SetEditedValue(settings, nameof(Settings.WindowPosition), _mainWindow.Location);
            }

            var columns = _fallback == null ? list.SaveState() : list.SaveChanges(_fallback.Columns, ReadSavedColumns);
            if (columns != null)
                PortableSettingsProvider.SetEditedValue(settings, nameof(Settings.UninstallerListViewState), columns);

            settings.Save();
            if (_fallback != null) RememberInitialLayout();
        }

        private static string ReadSavedColumns()
        {
            // Read the recovered file separately so other pending settings remain untouched.
            var recovered = new Settings();
            var layout = recovered.UninstallerListViewState;
            if (PortableSettingsProvider.IsFallback(recovered.PropertyValues[nameof(Settings.UninstallerListViewState)]))
                throw new IOException(Localisable.Error_SaveSettingsFailed);
            return layout;
        }
    }
}
