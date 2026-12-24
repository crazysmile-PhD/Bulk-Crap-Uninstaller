#nullable enable
using System;
using BulkCrapUninstaller.Functions.Tools;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class ProjectLinkTests
{
    [TestMethod]
    public void ReleaseChecksAcceptOnlyVersionTagsFromThisRepository()
    {
        const string tag = ProjectLinks.Repository + "/releases/tag/v6.4";
        Assert.AreEqual(new Version(6, 4), UpdateGrabber.ParseRelease(new Uri(tag)));
        Assert.AreEqual(new Version(6, 4), UpdateGrabber.ParseRelease(new Uri("tag/6.4", UriKind.Relative)));
        Assert.IsNull(UpdateGrabber.ParseRelease(new Uri(tag + "-other")));
        Assert.IsNull(UpdateGrabber.ParseRelease(new Uri("https://example.org/releases/tag/v9.8")));
        Assert.IsNull(UpdateGrabber.ParseRelease(new Uri("https://github.com/other/repo/releases/tag/v6.4")));
        Assert.IsNull(UpdateGrabber.ParseRelease(null));
    }

    [TestMethod]
    public void AboutLinksAreWebOnlyAndPreservePathCase()
    {
        var entry = new ApplicationUninstallerEntry { WebsiteText = "www.example.org/AppID?q=Case" };
        Assert.AreEqual("https://www.example.org/AppID?q=Case", entry.GetAboutUri()?.AbsoluteUri);
        foreach (var invalid in new[] { "file:///C:/apps/test.exe", @"C:\apps\test.exe", "shell:startup", "https://user@example.com", "javascript:void(0)" })
        {
            entry.WebsiteText = invalid;
            Assert.IsNull(entry.GetAboutUri(), invalid);
        }
    }
}
