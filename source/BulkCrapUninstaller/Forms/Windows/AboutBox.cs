/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Extensions;
using Klocman.Forms.Tools;

namespace BulkCrapUninstaller.Forms;

internal sealed class AboutBox : Form
{
    private static readonly ComponentResourceManager Captions = new(typeof(AboutBox));
    private static string Caption(string name) => Captions.GetString(name, CultureInfo.CurrentUICulture) ?? name;
    private readonly Font _title = new(SystemFonts.MessageBoxFont!.FontFamily, 16, FontStyle.Bold);

    internal AboutBox()
    {
        SuspendLayout();
        Text = Caption("Title");
        Icon = Resources.Icon_Logo;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MinimumSize = new Size(500, 430);
        ClientSize = new Size(650, 505);
        Padding = new Padding(18);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 5; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(Line($"BCUninstaller {Program.AssemblyVersion}", _title));
        layout.Controls.Add(Line($"{RuntimeInformation.FrameworkDescription}   ·   {RuntimeInformation.ProcessArchitecture}   ·   " +
                                 $"{Caption("Installed")} {Program.IsInstalled.ToYesNo()}"));
        layout.Controls.Add(Line(Caption("Copyright")));
        layout.Controls.Add(Line(Caption("Components")));
        var translators = Caption("Translators");
        var label = Line(translators);
        label.Margin = new Padding(3, 16, 3, 6);
        layout.Controls.Add(label);
        var credits = new ListBox
        {
            Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, AccessibleName = translators
        };
        credits.Items.AddRange(Contributors.Select(pair =>
                $"{CultureInfo.GetCultureInfo(pair.Culture).DisplayName}   —   {pair.Author}")
            .Order(StringComparer.CurrentCulture).ToArray());
        layout.Controls.Add(credits);

        var actions = new FlowLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0)
        };
        var close = DialogLayout.ActionButton(Caption("Close"));
        close.DialogResult = DialogResult.Cancel;
        DialogLayout.Primary(close);
        actions.Controls.Add(close);
        ActionButton("GitHub", () => PremadeDialogs.StartProcessSafely(ProjectLinks.Repository));
        ActionButton("License", MessageBoxes.DisplayLicense);
        ActionButton("Homepage", () => PremadeDialogs.StartProcessSafely(Resources.HomepageUrl));
        layout.Controls.Add(actions);
        Controls.Add(layout);
        AcceptButton = CancelButton = close;
        ActiveControl = close;
        ResumeLayout(true);

        void ActionButton(string key, Action action)
        {
            var button = DialogLayout.ActionButton(Caption(key));
            button.Click += (_, _) => action();
            actions.Controls.Add(button);
        }
    }

    private static Label Line(string text, Font? font = null) => new()
    {
        AutoSize = true, Text = text, Font = font, UseMnemonic = false, Dock = DockStyle.Fill,
        Margin = new Padding(3, 0, 3, 6)
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing) _title.Dispose();
        base.Dispose(disposing);
    }

    private static readonly (string Culture, string Author)[] Contributors =
    [
        ("en", "Marcin Szeniak"),
        ("ar", "MFM Dawdeh"),
        ("cs-CZ", "Richard Kahl"),
        ("de", "Dieter Hummel, Thomas Werk"),
        ("el", "buglocker"),
        ("es", "MS-PC2, Freddynic159, Emilio J. Grao"),
        ("fr", "Thierry Delaunay, Orphée V."),
        ("hu", "Phoenix (Döbröntei Sándor)"),
        ("it", "Luca Carrabba (luca.carrabba@yahoo.com)"),
        ("ja", "KKbion"),
        ("ko-KR", "ptrsk"),
        ("nl", "Jaap Kramer"),
        ("pl", "Marcin Szeniak"),
        ("pt-PT", "Artur Álvaro Pereira"),
        ("pt-BR", "Silvio Corral"),
        ("ru", "wvxwxvw, Kommprog"),
        ("sl", "Jadran Rudec"),
        ("sv", "@glecas"),
        ("tr", "Harun Güngör, @DogancanYr"),
        ("uk", "Serhii Horoshko"),
        ("vi", "wanwanvxt / Vũ Xuân Trường"),
        ("zh-Hans", "cc713"),
        ("zh-Hant", "Henryliu880922")
    ];
}
