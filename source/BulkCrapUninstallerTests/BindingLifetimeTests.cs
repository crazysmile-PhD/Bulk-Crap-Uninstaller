#nullable enable
using System;
using System.Globalization;
using System.Windows.Forms;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-64")]
public sealed class BindingLifetimeTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ADetachedControlCannotWriteBackEvenDuringTheSameEvent(bool duringEvent)
    {
        using var editor = new TextBox();
        var settings = new Settings { Language = "fr" };
        var binder = settings.SettingBinder;
        var remove = false;
        editor.TextChanged += (_, _) => { if (remove) binder.RemoveHandlers(this); };
        void Bind() => binder.BindProperty(editor, control => control.Text,
            nameof(editor.TextChanged), s => s.Language, this);
        Bind();
        binder.SendUpdates(this);
        Assert.AreEqual("fr", editor.Text);
        remove = duringEvent;
        if (!duringEvent) binder.RemoveHandlers(this);
        editor.Text = CultureInfo.GetCultureInfo("fr-CA").Name;
        Assert.AreEqual("fr", settings.Language);
        settings.Language = "zh-Hant";
        Assert.AreEqual("fr-CA", editor.Text);
        remove = false;
        Bind();
        binder.SendUpdates(this);
        Assert.AreEqual("zh-Hant", editor.Text);
        var writes = 0;
        settings.PropertyChanged += (_, evt) => { if (evt.PropertyName == nameof(settings.Language)) writes++; };
        editor.Text = CultureInfo.GetCultureInfo("el").Name;
        Assert.AreEqual("el", settings.Language);
        Assert.AreEqual(1, writes);
        binder.RemoveHandlers(this);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DetachingFromInsideTheGetterStopsTheCurrentTransferInEitherDirection(bool fromControl)
    {
        var settings = new Settings { Language = "fr" };
        var binder = settings.SettingBinder;
        var display = "en";
        EventHandler? changed = null;
        binder.Bind(value => display = value, () =>
        {
            binder.RemoveHandlers(this);
            return display;
        }, handler => changed += handler, handler => changed -= handler, s => s.Language, this);
        if (fromControl) changed!.Invoke(this, EventArgs.Empty);
        else binder.SendUpdates(this);
        Assert.IsNull(changed);
        Assert.AreEqual("en", display);
        Assert.AreEqual("fr", settings.Language);
    }
}
