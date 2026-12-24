/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman.Forms.Tools;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Windows.Forms;
using UninstallTools;
using UninstallTools.Lists;

namespace BulkCrapUninstaller.Controls
{
    internal sealed partial class AdvancedFilters : UserControl
    {
        public event EventHandler? CurrentListChanged;
        public event EventHandler? CurrentListFileNameChanged;
        public event EventHandler? FiltersChanged;
        public event EventHandler? UnsavedChangesChanged;

        private static readonly string DefaultUninstallListPath = Path.Combine(Program.AssemblyLocation.FullName, Resources.DefaultUninstallListFilename);
        private string _currentListFileName = string.Empty;
        private bool _unsavedChanges;

        public UninstallList? CurrentList => uninstallListEditor1.CurrentList;

        public bool UnsavedChanges
        {
            get { return _unsavedChanges; }
            private set
            {
                if (_unsavedChanges != value)
                {
                    _unsavedChanges = value;
                    UnsavedChangesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string CurrentListFileName
        {
            get { return _currentListFileName; }
            private set
            {
                if (_currentListFileName != value)
                {
                    _currentListFileName = value;
                    CurrentListFileNameChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public AdvancedFilters()
        {
            InitializeComponent();

            uninstallListEditor1.CurrentListChanged += OnCurrentListChanged;
            uninstallListEditor1.FiltersChanged += OnFiltersChanged;

            toolStripButtonDelete.Enabled = File.Exists(DefaultUninstallListPath);
        }

        internal bool AskToSaveUnsaved()
        {
            if (!UnsavedChanges || uninstallListEditor1.CurrentList == null)
                return true;

            switch (MessageBoxes.AskToSaveUninstallList())
            {
                case MessageBoxes.PressedButton.Cancel:
                    return false;
                case MessageBoxes.PressedButton.Yes:
                    return ShowSaveDialog();
                case MessageBoxes.PressedButton.No:
                    return true;
                default:
                    throw new InvalidEnumArgumentException();
            }
        }

        public void LoadUninstallList(UninstallList list)
        {
            CurrentListFileName = string.Empty;
            uninstallListEditor1.CurrentList = list;
        }

        public void LoadStartupList(string? fileName, bool useDefault)
        {
            if (!string.IsNullOrWhiteSpace(fileName)) LoadUninstallList(fileName);
            else if (useDefault && File.Exists(DefaultUninstallListPath)) LoadUninstallList(DefaultUninstallListPath);
        }

        private void LoadUninstallList(string fileName)
        {
            try
            {
                var result = UninstallList.ReadFromFile(fileName);

                CurrentListFileName = fileName;
                uninstallListEditor1.CurrentList = result;
                UnsavedChanges = false;
            }
            catch (Exception ex) when (Klocman.ExternalFailure.Path(ex) || ex is InvalidDataException)
            {
                MessageBoxes.OpenUninstallListError(
                    Localisable.MessageBoxes_Error_details + ex.Message);
            }
        }

        public void LoadUninstallList()
        {
            toolStripButtonOpenUl_Click(this, EventArgs.Empty);
        }

        private void OnCurrentListChanged(object? sender, EventArgs e)
        {
            if (CurrentList == null)
                CurrentListFileName = string.Empty;

            UnsavedChanges = false;
            CurrentListChanged?.Invoke(sender, e);
        }

        private void OnFiltersChanged(object? sender, EventArgs e)
        {
            UnsavedChanges = true;
            FiltersChanged?.Invoke(sender, e);
        }

        private void openUlDialog_FileOk(object? sender, CancelEventArgs e)
        {
            LoadUninstallList(openUlDialog.FileName);
        }

        private void saveUlDialog_FileOk(object? sender, CancelEventArgs e)
        {
            e.Cancel = !Save(saveUlDialog.FileName);
        }

        // Export a separate snapshot. Neither changing nor saving the open
        // editor is part of this operation.
        internal void ExportSelection(IEnumerable<ApplicationUninstallerEntry> entries)
        {
            var list = UninstallList.FromSelection(entries);
            if (list == null) return;
            using var dialog = new SaveFileDialog
            {
                DefaultExt = "bcul",
                Filter = saveUlDialog.Filter,
                Title = saveUlDialog.Title,
                RestoreDirectory = true
            };
            if (dialog.ShowDialog(this) == DialogResult.OK) WriteList(list, dialog.FileName);
        }

        private bool Save(string path)
        {
            if (CurrentList == null || !WriteList(CurrentList, path)) return false;
            CurrentListFileName = path;
            UnsavedChanges = false;
            return true;
        }

        private static bool WriteList(UninstallList list, string path)
        {
            try
            {
                list.SaveToFile(path);
                return true;
            }
            catch (Exception ex) when (Klocman.ExternalFailure.Path(ex) || ex is InvalidDataException or System.Xml.XmlException)
            {
                MessageBoxes.SaveUninstallListError(ex.Message);
                return false;
            }
        }

        private void ShowSaveDialog(object? sender, EventArgs e)
        {
            ShowSaveDialog();
        }

        private bool ShowSaveDialog()
        {
            SetPath(saveUlDialog);
            return saveUlDialog.ShowDialog(this) == DialogResult.OK && !UnsavedChanges;
        }

        private void SetPath(FileDialog dialog)
        {
            dialog.InitialDirectory = Path.GetDirectoryName(CurrentListFileName) ?? string.Empty;
            dialog.FileName = Path.GetFileName(CurrentListFileName);
        }

        private void toolStripButtonOpenUl_Click(object? sender, EventArgs e)
        {
            if (!AskToSaveUnsaved()) return;
            SetPath(openUlDialog);
            openUlDialog.ShowDialog(this);
        }

        private void toolStripButtonSaveUlDef_Click(object? sender, EventArgs e)
        {
            if (Save(DefaultUninstallListPath)) toolStripButtonDelete.Enabled = true;
        }

        private void toolStripButtonToBasicFilters_Click(object? sender, EventArgs e)
        {
            if (!AskToSaveUnsaved()) return;

            uninstallListEditor1.CurrentList = null;
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<IEnumerable<ApplicationUninstallerEntry>>? SelectedEntryGetter { get; set; }

        private void toolStripButtonAddSelectedAsFilters_Click(object? sender, EventArgs e)
        {
            if (SelectedEntryGetter != null) AddSelected(SelectedEntryGetter(), false);
        }

        internal void AddSelected(IEnumerable<ApplicationUninstallerEntry> entries, bool exclude)
        {
            if (CurrentList == null) return;
            CurrentList.AddApplications(entries, exclude);
            uninstallListEditor1.PopulateList();
            OnFiltersChanged(this, EventArgs.Empty);
        }

        private void toolStripButtonDelete_Click(object? sender, EventArgs e)
        {
            try
            {
                File.Delete(DefaultUninstallListPath);

                toolStripButtonDelete.Enabled = false;
            }
            catch (Exception ex) when (Klocman.ExternalFailure.Path(ex))
            {
                PremadeDialogs.GenericError(ex);
            }
        }
    }
}
