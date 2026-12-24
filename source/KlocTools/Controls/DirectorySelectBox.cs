/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.ComponentModel;
using System.IO;
using System.Windows.Forms;

namespace Klocman.Controls;

public sealed partial class DirectorySelectBox : UserControl
{
    private string _directory = string.Empty;

    public DirectorySelectBox() => InitializeComponent();

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public string DirectoryPath
    {
        get => _directory;
        set
        {
            textBox1.Text = value;
            if (_directory == value) return;
            _directory = value;
            DirectoryPathChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? DirectoryPathChanged;

    private void button1_Click(object? sender, EventArgs e)
    {
        folderBrowserDialog.SelectedPath = DirectoryPath;
        if (folderBrowserDialog.ShowDialog(this) == DialogResult.OK)
            DirectoryPath = folderBrowserDialog.SelectedPath;
    }

    private void textBox1_Validating(object? sender, CancelEventArgs e) =>
        DirectoryPath = textBox1.Text.Trim().Trim('"');

    private static string? DroppedFolder(DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] { Length: 1 } paths ||
            !Path.IsPathFullyQualified(paths[0]) || !Directory.Exists(paths[0])) return null;
        return paths[0];
    }

    private static DragDropEffects Effect(DragEventArgs e) =>
        (e.AllowedEffect & DragDropEffects.Link) != 0 ? DragDropEffects.Link : e.AllowedEffect & DragDropEffects.Copy;

    internal void OnDragEnter(object? sender, DragEventArgs e) =>
        e.Effect = DroppedFolder(e) == null ? DragDropEffects.None : Effect(e);

    internal void OnDragDrop(object? sender, DragEventArgs e)
    {
        var path = DroppedFolder(e);
        e.Effect = path == null ? DragDropEffects.None : Effect(e);
        if (path != null && e.Effect != DragDropEffects.None) DirectoryPath = path;
    }
}
