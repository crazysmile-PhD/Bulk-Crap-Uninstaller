#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using Klocman;
using Klocman.Tools;
using Klocman.WindowsInstaller;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders;
using UninstallTools.Junk.Finders.Registry;
using UninstallTools.Startup;

internal static class CompareEngines
{
    private static readonly string Workspace = Environment.GetEnvironmentVariable("GITHUB_WORKSPACE")!;
    private static readonly string Out = Path.Combine(Workspace, "measurements");
    private static readonly string Temp = Environment.GetEnvironmentVariable("RUNNER_TEMP")!;
    private const StringComparison CI = StringComparison.OrdinalIgnoreCase;
    private const string Build = "new";
    private static readonly JsonObject Report = new();
    private static void Save() => File.WriteAllText(Path.Combine(Out, Build + "-engine.json"),Report.ToJsonString());

    private static int Main()
    {
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted") return 2;
        try
        {
            var info = JsonNode.Parse(File.ReadAllText(Path.Combine(Out, "app.json")))!.AsObject();
            var before = Inventory();
            var target = before.Single(x => string.Equals(x.RegistryPath, info["registration"]!.GetValue<string>(), CI));
            if (!target.IsRegistered || target.IsProtected || !RegistryRemoval.IsRegistration(target.RegistryPath!))
                throw new InvalidDataException("Invalid uninstall registration");
            var errors = new List<Exception>();
            var startup = StartupManager.GetAllStartupItems(StartupManager.CreateDefaultSources(),errors.Add);
            StartupManager.AssignStartupEntries(before,startup,UninstallToolsGlobalConfig.StockProgramFiles);
            if (errors.Count != 0) throw new AggregateException(errors);
            new TargetedReferences().CaptureInstallerLinks(target);
            Report["build"] = Build;
            Report["engineSha"] = Digest(typeof(JunkManager).Assembly.Location);
            Report["name"] = target.DisplayName;
            Report["trimmed"] = target.DisplayNameTrimmed;
            Report["registeredRoot"] = target.ConfirmedInstallLocation;
            Report["displayIcon"] = target.DisplayIcon;
            Report["uninstaller"] = target.UninstallerFullFilename;
            Save();
            RegistryInstallRoot.Capture(target);
            UninstallTools.Junk.Finders.Drive.FactoryFile.Capture(target);
            Report["capturedRoot"] = target.CapturedRegistryRoot;
            Report["capturedExecutable"] = target.CapturedRegistryExecutable;
            Save();
            Script("repeat", "Remove");
            Script("repeat-evidence","Vendor");
            if (!RemovalPolicy.RegistrationRemoved(target)) throw new IOException("Product still registered");
            var remaining = Inventory();
            var snapshot = new InventorySnapshot(remaining,true);
            var exe = info["exe"]!.GetValue<string>();
            var name = Path.GetFileNameWithoutExtension(exe);
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var watched in info["watch"]!.AsArray())known.Add(watched!.GetValue<string>());
            foreach(var root in new[]{@"HKEY_CURRENT_USER\Software",@"HKEY_LOCAL_MACHINE\Software"})
            foreach(var id in new[]{name,target.DisplayNameTrimmed,info["name"]!.GetValue<string>()}.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if(string.IsNullOrWhiteSpace(id) || id.Contains('\\')) continue;
                known.Add(root+@"\Classes\"+id);
                known.Add(root+"\\"+id);
                known.Add(root+@"\Microsoft\Windows\CurrentVersion\App Paths\"+id+".exe");
                if(!string.IsNullOrWhiteSpace(target.Publisher))known.Add(root+"\\"+target.Publisher+"\\"+id);
            }
            // Take an independent baseline before scanning, including keys that the review may miss.
            Report["registryBefore"]=Observe(known);
            Report["readOnly"]=true;
            Save();
            var timer=Stopwatch.StartNew();
            var review=new CleanupReview(snapshot, warn => JunkManager.FindJunk([target],remaining,_=>{},
                UninstallToolsGlobalConfig.StockProgramFiles,warn,JunkSearchMode.Deep,true), afterUninstall:true);
            var selected=CleanupSelection.Recommended(review.Candidates);
            var automatic=new HashSet<IJunkResult>(review.AutomaticItems,ReferenceEqualityComparer.Instance);
            timer.Stop();
            var description=new JsonArray();
            var keyPaths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var item in review.Candidates)
            {
                string path=item switch
                {
                    FileSystemJunk fs=>fs.ReviewedPath,
                    RegistryKeyJunk key=>key.FullRegKeyPath,
                    _=>item.GetDisplayName()
                };
                if(item is RegistryKeyJunk and not RegistryValueJunk)keyPaths.Add(path);
                description.Add(new JsonObject {
                    ["name"]=item.GetDisplayName(), ["source"]=item.Source?.GetType().Name,
                    ["kind"]=item.GetType().Name, ["path"]=path,
                    ["isDirectory"]=item is FileSystemJunk { Path: DirectoryInfo },
                    ["score"]=item.Confidence.RawConfidence, ["level"]=item.Confidence.Level.ToString(),
                    ["selected"]=selected.Contains(item), ["automatic"]=automatic.Contains(item)
                });
            }
            Report["candidates"]=description;
            Report["selected"]=selected.Count;
            Report["unchecked"]=description.Count-selected.Count;
            Report["automatic"]=automatic.Count;
            Report["elapsedMs"]=timer.Elapsed.TotalMilliseconds;
            Report["actions"]=review.Actions.Count;
            Report["keysRemoved"]=0;
            Report["warnings"]=JsonSerializer.SerializeToNode(review.Warnings.Select(w=>w.Message).ToArray());
            Save();

            // Never start removal, import a registry export or create artificial registrations.
            Report["registryAfter"]=Observe(known);
            Report["registryCandidates"]=Observe(keyPaths);
            Save();
            Script("repeat-evidence","New");
            if(review.Warnings.Count>0)throw new AggregateException(review.Warnings);
            if(!JsonNode.DeepEquals(Report["registryAfter"],Report["registryBefore"]))
                throw new IOException("Monitored registry state changed during review.");
            if(review.Actions.Count!=0 || CleanupSelection.HasConflict(review.Candidates,selected.ToArray()))
                throw new IOException("Unexpected action or conflicting review selection.");
            Console.WriteLine($"REVIEW {target.DisplayName}: {description.Count} visible, {selected.Count} checked, {automatic.Count} eligible, no cleanup.");
            return 0;
        }
        catch(Exception error){Report["error"]=error.ToString();Save();Console.Error.WriteLine(error);return 1;}
    }

    private static IList<ApplicationUninstallerEntry> Inventory()
    {
        var errors = new List<Exception>();
        var factory = new RegistryFactory(MsiProduct.EnumerateProducts(CancellationToken.None).ToArray());
        var result = factory.GetUninstallerEntries(_=>{},errors.Add);
        if(errors.Count>0) throw new AggregateException(errors);
        return result;
    }

    private static string Digest(string path)
    {
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
    private static string Export(string key)
    {
        var path=Path.Combine(Temp,Guid.NewGuid().ToString("N")+".reg");
        RegistryBackup.Export(path,[key]);
        return path;
    }
    private static JsonObject Observe(IEnumerable<string> keys)
    {
        var result=new JsonObject();
        foreach(var path in keys)
        {
            using var key=RegistryTools.OpenRegistryKey(path);
            if(key==null)continue;
            var file=Export(path);
            result[path]=new JsonObject{ ["sha"]=Digest(file), ["keys"]=File.ReadAllLines(file).Count(l=>l.StartsWith("[HKEY_",StringComparison.OrdinalIgnoreCase)), ["names"]=JsonSerializer.SerializeToNode(File.ReadAllLines(file).Where(l=>l.StartsWith("[HKEY_",StringComparison.OrdinalIgnoreCase)).Select(l=>l.TrimEnd(']').Substring(1)).ToArray()) };
        }
        return result;
    }
    private static void Script(string name,string stage) =>
        Run("pwsh.exe","-NoProfile","-File",Path.Combine(Workspace,@".github\scripts\measure",name+".ps1"),"-Stage",stage);
    private static void Run(string name,params string[] args)
    {
        var start=new ProcessStartInfo(name){UseShellExecute=false};
        foreach(var arg in args)start.ArgumentList.Add(arg);
        using var process=Process.Start(start)??throw new IOException("Start failed");
        if(!process.WaitForExit(400000)||process.ExitCode!=0)throw new IOException("Failure in "+name+" "+string.Join(" ",args));
    }
}
