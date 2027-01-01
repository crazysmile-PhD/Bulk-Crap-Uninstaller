#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-52")]
public sealed class RelatedRetryTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFailedLookupCanBeRetriedAndOnlyTheSuccessfulPageIsCached(bool useButton)
    {
        var calls = 0;
        var reports = 0;
        Task<List<RelatedUninstallerAdder.Candidate>> Find(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ++calls == 1
                ? Task.FromException<List<RelatedUninstallerAdder.Candidate>>(new InvalidOperationException())
                : Task.FromResult<List<RelatedUninstallerAdder.Candidate>>([new(new ApplicationUninstallerEntry(), "Example")]);
        }
        using var wizard = new BeginUninstallTaskWizard(Find, _ => reports++) { Opacity = 0 };
        wizard.Show();
        var tabs = wizard.Controls.OfType<TabControl>().Single();
        var related = tabs.TabPages[1];
        tabs.SelectedIndex = 1;
        Assert.AreEqual(1, reports);
        Assert.IsFalse(related.UseWaitCursor);
        Assert.IsEmpty(related.Controls.OfType<RelatedUninstallerAdder>().ToList());
        if (useButton) related.Controls.OfType<Button>().Single().PerformClick();
        else
        {
            tabs.SelectedIndex = 0;
            tabs.SelectedIndex = 1;
        }
        Assert.AreEqual(2, calls);
        var page = related.Controls.OfType<RelatedUninstallerAdder>().Single();
        Assert.HasCount(1, related.Controls);
        tabs.SelectedIndex = 0;
        tabs.SelectedIndex = 1;
        Assert.AreSame(page, related.Controls.OfType<RelatedUninstallerAdder>().Single());
        Assert.AreEqual(2, calls);
        Assert.AreEqual(1, reports);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OneLookupInFlightAndNoPublicationAfterClose(bool fail)
    {
        var pending = new TaskCompletionSource<List<RelatedUninstallerAdder.Candidate>>();
        var calls = 0;
        var reports = 0;
        var captured = CancellationToken.None;
        using var wizard = new BeginUninstallTaskWizard(token =>
        {
            calls++;
            captured = token;
            return pending.Task;
        }, _ => reports++) { Opacity = 0 };
        wizard.Show();
        var tabs = wizard.Controls.OfType<TabControl>().Single();
        tabs.SelectedIndex = 1;
        tabs.SelectedIndex = 0;
        tabs.SelectedIndex = 1;
        Assert.AreEqual(1, calls);
        Assert.IsTrue(tabs.TabPages[1].UseWaitCursor);
        wizard.Close();
        Assert.IsTrue(captured.IsCancellationRequested);
        if (fail) pending.SetException(new InvalidOperationException());
        else pending.SetResult([]);
        Application.DoEvents();
        Assert.AreEqual(0, reports);
        Assert.IsTrue(wizard.IsDisposed);
    }

    [TestMethod]
    public void ARejectedBindingLeavesNoPartialListOrDuplicateControls()
    {
        var calls = 0;
        var reports = 0;
        using var wizard = new BeginUninstallTaskWizard(
            _ => Task.FromResult<List<RelatedUninstallerAdder.Candidate>>(++calls == 1 ? null! : []),
            error => { Assert.IsInstanceOfType<ArgumentException>(error); reports++; }) { Opacity = 0 };
        wizard.Show();
        var tabs = wizard.Controls.OfType<TabControl>().Single();
        var related = tabs.TabPages[1];
        tabs.SelectedIndex = 1;
        Assert.HasCount(1, related.Controls);
        Assert.IsInstanceOfType<Button>(related.Controls[0]);
        tabs.SelectedIndex = 0;
        tabs.SelectedIndex = 1;
        Assert.HasCount(1, related.Controls);
        Assert.IsInstanceOfType<RelatedUninstallerAdder>(related.Controls[0]);
        Assert.AreEqual(1, reports);
        Assert.AreEqual(2, calls);
    }
}
