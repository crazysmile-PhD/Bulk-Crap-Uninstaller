/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Threading.Tasks;
using Klocman.Tools;
using UninstallTools.Properties;

namespace UninstallTools.Factory;

public sealed class WindowsFeatureFactory : IIndependantUninstallerFactory
{
    private static readonly string Dism = Path.Combine(Environment.SystemDirectory, "Dism.exe");
    public static bool IsAvailable => File.Exists(Dism);

    public string DisplayName => Localisation.Progress_AppStores_WinFeatures;

    public IList<ApplicationUninstallerEntry> GetUninstallerEntries(
        ListGenerationProgress.ListGenerationCallback progressCallback)
    {
        if (!IsAvailable) return [];
        // A stalled WMI provider must not block shutdown or mutate a partial scan.
        return Task.Run(QueryEnabledFeatures).WaitAsync(TimeSpan.FromSeconds(40)).GetAwaiter().GetResult();
    }

    private static List<ApplicationUninstallerEntry> QueryEnabledFeatures()
    {
        using var searcher = new ManagementObjectSearcher("SELECT Name, Caption FROM Win32_OptionalFeature WHERE InstallState = 1");
        searcher.Options.Timeout = TimeSpan.FromSeconds(35);
        searcher.Options.Rewindable = false;
        using var features = searcher.Get();
        var entries = new List<ApplicationUninstallerEntry>();
        foreach (ManagementObject feature in features)
        {
            using (feature)
            {
                if (CreateEntry(feature["Name"] as string, feature["Caption"] as string) is { } entry)
                    entries.Add(entry);
            }
        }
        return entries;
    }

    private static readonly SearchValues<char> FeatureCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_-.");

    internal static ApplicationUninstallerEntry? CreateEntry(string? name, string? caption)
    {
        // Only accept a single feature identifier. Captions are display data, never command text.
        if (string.IsNullOrWhiteSpace(name) ||
            name.AsSpan().ContainsAnyExcept(FeatureCharacters)) return null;

        var target = $"/online /disable-feature /featurename=\"{name}\"";
        return new ApplicationUninstallerEntry
        {
            RawDisplayName = string.IsNullOrWhiteSpace(caption) ? name : caption,
            UninstallString = $"\"{Dism}\" /norestart {target}",
            QuietUninstallString = $"\"{Dism}\" /norestart /quiet {target}",
            UninstallerKind = UninstallerType.WindowsFeature,
            Publisher = "Microsoft Corporation",
            IsValid = true,
            Is64Bit = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? MachineType.ARM64 : MachineType.X64,
            RatingId = "WindowsFeature_" + name
        };
    }
}
