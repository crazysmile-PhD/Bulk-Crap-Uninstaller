#nullable enable
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Klocman;

namespace BulkCrapUninstaller.Functions.Tools;

internal static class UpdateGrabber
{
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        CheckCertificateRevocationList = true
    })
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    // Only inspect GitHub's redirect. Never follow a URL supplied by the response.
    internal static async Task<Version> CheckLatestVersionAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, ProjectLinks.LatestRelease);
        using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Found or HttpStatusCode.MovedPermanently or HttpStatusCode.TemporaryRedirect
            && ParseRelease(response.Headers.Location) is { } version) return version;

        throw new InvalidDataException("GitHub did not return a release tag for this project.");
    }

    internal static Version? ParseRelease(Uri? location)
    {
        const string prefix = ProjectLinks.Repository + "/releases/tag/";
        if (location == null || !Uri.TryCreate(ProjectLinks.LatestRelease, location, out var target)
            || !target.AbsoluteUri.StartsWith(prefix, StringComparison.Ordinal)) return null;

        var tag = target.AbsoluteUri.AsSpan(prefix.Length);
        if (tag.StartsWith("v", StringComparison.OrdinalIgnoreCase)) tag = tag[1..];
        return Version.TryParse(tag, out var version) ? version : null;
    }
}
