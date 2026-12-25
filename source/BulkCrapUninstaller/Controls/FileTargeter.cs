/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;

namespace BulkCrapUninstaller.Controls
{
    internal partial class FileTargeter : UserControl
    {
        public FileTargeter()
        {
            InitializeComponent();
        }

        private void ProcessFiles(ICollection<string> files) =>
            DirectoriesSelected?.Invoke(this, new DirectoriesSelectedEventArgs(ApplicationTargets.Directories(files)));

        public event EventHandler<DirectoriesSelectedEventArgs>? DirectoriesSelected;

        private void button1_Click(object? sender, EventArgs e)
        {
            if (openFileDialog1.ShowDialog(this) == DialogResult.OK) ProcessFiles(openFileDialog1.FileNames);
        }

        private void button2_Click(object? sender, EventArgs e)
        {
            var path = MessageBoxes.SelectFolder(Localisable.FileTargeter_SelectDirectoryWithAppsToRemove);
            if (!string.IsNullOrWhiteSpace(path)) ProcessFiles([path]);
        }
    }

    internal sealed class DirectoriesSelectedEventArgs : EventArgs
    {
        public DirectoriesSelectedEventArgs(ICollection<DirectoryInfo> selectedFiles)
        {
            SelectedFiles = selectedFiles;
        }

        public ICollection<DirectoryInfo> SelectedFiles { get; }
    }
}
