using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;

namespace BCU.Wpf.Services;

public sealed class DiscoveryService
{
    // Read after LoadAsync completes. A successful scan may still have partial failures.
    public IReadOnlyList<string> Warnings { get; private set; } = Array.Empty<string>();

    public async Task<IList<ApplicationUninstallerEntry>> LoadAsync(IProgress<string> progress = null)
    {
        var warnings = new ConcurrentQueue<string>();
        var result = await Task.Run(() =>
        {
            var helperDirectory = Path.GetDirectoryName(typeof(ApplicationUninstallerEntry).Assembly.Location)
                ?? AppContext.BaseDirectory;
            foreach (var helper in new[] { "SteamHelper.exe", "OculusHelper.exe", "StoreAppHelper.exe", "ScriptHelper.exe" })
            {
                if (!File.Exists(Path.Combine(helperDirectory, helper)))
                    warnings.Enqueue($"Missing {helper}; its application sources may be unavailable.");
            }

            var options = new ApplicationDiscoveryOptions
            {
                ScanWinUpdates = false,
                AutoDetectCustomProgramFiles = true,
                Automation = new UninstallAutomationOptions { Enabled = true }
            };
            var progressLock = new object();
            string previousMessage = null;
            return ApplicationUninstallerFactory.GetUninstallerEntries(report =>
            {
                var message = report.Message;
                if (string.IsNullOrWhiteSpace(message)) return;
                lock (progressLock)
                {
                    if (message == previousMessage) return;
                    previousMessage = message;
                    progress?.Report(message);
                }
            }, options, error => warnings.Enqueue(error.Message));
        });
        Warnings = warnings.Distinct().ToArray();
        return result;
    }
}
