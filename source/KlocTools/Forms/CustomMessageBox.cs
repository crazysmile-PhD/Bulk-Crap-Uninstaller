#nullable enable
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Klocman.Forms;

internal sealed record CmbBasicSettings(string? Title, string? LargeHeading, string? SmallExplanation,
    Icon? IconSet, string? LeftButton, string? MiddleButton, string RightButton)
{
    internal CmbBasicSettings(string? title, string? heading, string? details, Icon? icon, string rightButton)
        : this(title, heading, details, icon, null, null, rightButton) { }

    internal CmbBasicSettings(string? title, string? heading, string? details, Icon? icon, string middleButton, string rightButton)
        : this(title, heading, details, icon, null, middleButton, rightButton) { }
}

internal sealed class CmbCheckboxSettings(string text)
{
    internal string Text { get; } = text;
    internal bool DisableMiddleButton { get; init; }
    internal bool? Result { get; set; }
}

// Use the system dialog for keyboard navigation, scaling, accessibility and text selection.
// The caller always supplies Cancel, No, Skip or Close as the last choice.
internal static class CustomMessageBox
{
    internal enum PressedButton { None, Right, Middle, Left }

    internal static PressedButton ShowDialog(Form? owner, CmbBasicSettings settings, CmbCheckboxSettings? remember = null)
    {
        if (owner is { IsDisposed: true } or { Disposing: true }) return PressedButton.None;
        if (owner is { InvokeRequired: true })
            return owner.Invoke(() => ShowDialog(owner, settings, remember));

        var page = CreatePage(settings, remember);
        var result = owner is { Visible: true }
            ? TaskDialog.ShowDialog(owner, page, TaskDialogStartupLocation.CenterOwner)
            : TaskDialog.ShowDialog(page, TaskDialogStartupLocation.CenterScreen);
        var choice = GetChoice(page, result);
        if (remember != null && choice != PressedButton.None) remember.Result = page.Verification?.Checked;
        return choice;
    }

    internal static PressedButton GetChoice(TaskDialogPage page, TaskDialogButton result)
    {
        if (result == page.DefaultButton) return PressedButton.Right;
        var index = page.Buttons.IndexOf(result);
        if (index < 0) return PressedButton.None;
        return index == 0 && page.Buttons.Count == 3 ? PressedButton.Left : PressedButton.Middle;
    }

    internal static TaskDialogPage CreatePage(CmbBasicSettings settings, CmbCheckboxSettings? remember)
    {
        var page = new TaskDialogPage
        {
            Caption = settings.Title ?? Application.ProductName ?? string.Empty,
            Heading = settings.LargeHeading ?? string.Empty,
            Text = settings.SmallExplanation ?? string.Empty,
            AllowCancel = true,
            EnableLinks = false,
            Icon = settings.IconSet == SystemIcons.Error ? TaskDialogIcon.Error
                : settings.IconSet == SystemIcons.Warning ? TaskDialogIcon.Warning
                : settings.IconSet == SystemIcons.Shield ? TaskDialogIcon.Shield : TaskDialogIcon.Information
        };
        if (!string.IsNullOrEmpty(settings.LeftButton))
            page.Buttons.Add(new TaskDialogButton(settings.LeftButton));
        if (!string.IsNullOrEmpty(settings.MiddleButton))
        {
            var middle = new TaskDialogButton(settings.MiddleButton);
            page.Buttons.Add(middle);
            if (remember != null)
            {
                var check = new TaskDialogVerificationCheckBox(remember.Text, false);
                page.Verification = check;
                if (remember.DisableMiddleButton)
                    check.CheckedChanged += (_, _) => middle.Enabled = !check.Checked;
            }
        }
        var dismiss = new TaskDialogButton(settings.RightButton);
        page.Buttons.Add(dismiss);
        page.DefaultButton = dismiss;
        return page;
    }
}
