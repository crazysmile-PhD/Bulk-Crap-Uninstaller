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

namespace BulkCrapUninstaller.Functions.Tools
{
    internal sealed class SettingTools
    {
        private readonly MainWindow _mainWindow;

        public SettingTools(SettingBinder<Settings> settingSet, MainWindow mainWindow)
        {
            Selected = settingSet;
            _mainWindow = mainWindow;
        }

        public SettingBinder<Settings> Selected { get; }

        public void LoadSettings()
        {
            if (Selected.Settings.MiscFirstRun) return;

            RestoreWindow(_mainWindow, Selected.Settings, Screen.AllScreens.Select(s => s.WorkingArea));
            _mainWindow.uninstallerObjectListView.RestoreState(Selected.Settings.UninstallerListViewState);
        }

        internal static void RestoreWindow(Form window, Settings settings, IEnumerable<Rectangle> workAreas)
        {
            var size = settings.WindowSize;
            if (settings.MiscFirstRun || size.Width <= 0 || size.Height <= 0 ||
                size.Width < window.MinimumSize.Width || size.Height < window.MinimumSize.Height) return;

            window.Size = size;
            // The origin is a valid saved position. Keep default placement if a monitor was removed.
            var target = new Rectangle(settings.WindowPosition, size);
            if (workAreas.Any(area => area.IntersectsWith(target)))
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
            Selected.Settings.WindowState = _mainWindow.WindowState;
            if (_mainWindow.WindowState == FormWindowState.Normal)
            {
                Selected.Settings.WindowSize = _mainWindow.Size;
                Selected.Settings.WindowPosition = _mainWindow.Location;
            }

            Selected.Settings.UninstallerListViewState = _mainWindow.uninstallerObjectListView.SaveState();
            Selected.Settings.Save();
        }
    }
}
