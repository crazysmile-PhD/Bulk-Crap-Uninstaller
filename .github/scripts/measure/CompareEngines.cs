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
using Microsoft.Win32;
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
#if ORIGINAL
    private const string Build = "original";
#else
    private const string Build = "new";
#endif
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
#if ORIGINAL
            Script("repeat", "Remove");
            Script("repeat-evidence","Vendor");
#else
            RegistryInstallRoot.Capture(target);
            UninstallTools.Junk.Finders.Drive.FactoryFile.Capture(target);
            Report["capturedRoot"] = target.CapturedRegistryRoot;
            Report["capturedExecutable"] = target.CapturedRegistryExecutable;
            Save();
            Run("dotnet",Path.Combine(Workspace,@"reference\source\TestProbe\bin\TestProbe.dll"));
#endif
            if (!RemovalPolicy.RegistrationRemoved(target)) throw new IOException("Product still registered");
            var remaining = Inventory();
            var snapshot = new InventorySnapshot(remaining,true);
            var roots = info["roots"]!.AsArray().Select(v=>Path.TrimEndingDirectorySeparator(v!.GetValue<string>())).ToArray();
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
            CleanupReview Review() =>
#if ORIGINAL
                new(snapshot, warn => JunkManager.FindJunk([target],remaining,_=>{},UninstallToolsGlobalConfig.StockProgramFiles,warn,JunkSearchMode.Targeted));
#else
                new(snapshot, warn => JunkManager.FindJunk([target],remaining,_=>{},UninstallToolsGlobalConfig.StockProgramFiles,warn,JunkSearchMode.Deep,true), afterUninstall:true);
#endif
            foreach(var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                using var scheme = hive.OpenSubKey(@"SOFTWARE\Classes\" + name);
                if (scheme == null) continue;
                using var cmd = scheme.OpenSubKey(@"shell\open\command");
                Console.WriteLine($"CLASS {scheme.Name} fields={string.Join(',', scheme.GetValueNames())} title={scheme.GetValue("")} command={cmd?.GetValue("")}");
            }
            var review=Review();
            if (review.Warnings.Count>0) throw new AggregateException(review.Warnings);
#if ORIGINAL
            // Original targeted UI pre-checks direct results. Accept those checks.
            var selected=review.Candidates.Where(i=>i.Confidence.HasDirectEvidence).ToArray();
#else
            var selected=review.AutomaticItems.ToArray();
#endif
            var description = new JsonArray();
            foreach (var item in review.Candidates)
            {
                description.Add(new JsonObject { ["name"]=item.GetDisplayName(),["source"]=item.Source?.GetType().Name,
                    ["selected"]=selected.Contains(item), ["kind"]=item.GetType().Name });
                if(item is RegistryKeyJunk key and not RegistryValueJunk)known.Add(key.FullRegKeyPath);
            }
            Report["candidates"]=description;
            Report["selected"]=selected.Length;
            Report["registryBefore"]=Observe(known);
            Save();
            if(selected.Length>0 && !review.TryBeginRemoval(snapshot,selected,()=>{}))throw new IOException("Review rejected.");
            var deletedKeys = new List<(RegistryKeyJunk Item,string Export,string Hash)>();
            var deletedFiles = new List<(string File,string Copy)>();
            var deletedDirectories = new List<string>();
            foreach(var item in review.Actions)
            {
                if(item.Application!=target)throw new IOException("Wrong application.");
                if(item is RegistryKeyJunk key and not RegistryValueJunk)
                {
                    var expected=Export(key.FullRegKeyPath);
#if ORIGINAL
                    review.Process(item);
                    var backup=expected;
#else
                    var previous=review.RegistryBackups.Count;
                    review.Process(item);
                    if(review.RegistryBackups.Count!=previous+1)throw new IOException("No automatic backup.");
                    var backup=review.RegistryBackups.Last();
#endif
                    if(key.RegKeyExists() || Digest(backup)!=Digest(expected))throw new IOException("Export or removal differs.");
                    deletedKeys.Add((key,backup,Digest(expected)));
                }
#if ORIGINAL
                // The original targeted review can preselect the entire confirmed
                // installation. Snapshot exactly that tree, including empty directories.
                else if(item is FileSystemJunk { Path: DirectoryInfo } folder &&
                    folder.ReviewedPath.Equals(info["installDir"]!.GetValue<string>(),CI) &&
                    roots.Contains(folder.ReviewedPath,StringComparer.OrdinalIgnoreCase) &&
                    !FileSystemGuard.HasLink(folder.ReviewedPath))
                {
                    var stack = new Stack<string>();
                    stack.Push(folder.ReviewedPath);
                    while(stack.TryPop(out var dir))
                    {
                        deletedDirectories.Add(dir);
                        foreach(var path in Directory.EnumerateFileSystemEntries(dir))
                        {
                            if(FileSystemGuard.HasLink(path))throw new IOException("Link in installation.");
                            if(Directory.Exists(path)) { stack.Push(path); continue; }
                            var copy=Path.Combine(Temp,Guid.NewGuid().ToString("N"));
                            File.Copy(path,copy);
                            deletedFiles.Add((path,copy));
                        }
                    }
                    review.Process(item);
                    if(Directory.Exists(folder.ReviewedPath))throw new IOException("Directory removal failed.");
                    Report["folderRemoved"]=folder.ReviewedPath;
                }
#endif
                else if(item is FileSystemJunk { Path: FileInfo } file &&
                    roots.Any(root=>file.ReviewedPath.StartsWith(root+"\\",CI)) && !FileSystemGuard.HasLink(file.ReviewedPath))
                {
#if ORIGINAL
                    var copy=Path.Combine(Temp,Guid.NewGuid().ToString("N"));
                    File.Copy(file.ReviewedPath,copy);
                    deletedFiles.Add((file.ReviewedPath,copy));
#endif
                    review.Process(item);
                    if(File.Exists(file.ReviewedPath))throw new IOException("Removal failed.");
                }
                else throw new IOException("Selection outside monitored files or keys: "+item.GetDisplayName());
            }
            Report["registryAfter"]=Observe(known);
            Report["keysRemoved"]=deletedKeys.Count;
            Report["actions"]=review.Actions.Count;
            Save();
            Script("repeat-evidence",Build=="original"?"Original":"New");
            // Restore the control before running the other build. Verify actual .reg imports
            // of this build's automatic backups only after recording the post-clean state.
            foreach(var dir in deletedDirectories) Directory.CreateDirectory(dir);
            foreach(var (file,copy) in deletedFiles)File.Copy(copy,file);
#if ORIGINAL
            Script("repeat-evidence","Restored");
#endif
            foreach(var (item,export,hash) in deletedKeys)
            {
                Run("reg.exe","import",export);
                if(Digest(Export(item.FullRegKeyPath))!=hash)throw new IOException("Registry round trip differs.");
            }
            Report["restored"]=deletedKeys.Count;
            if(!JsonNode.DeepEquals(Observe(known),Report["registryBefore"]))throw new IOException("Registry changed.");
            Save();
#if !ORIGINAL
            // These controls are deliberately separate from the real residual measurements.
            const string appPaths=@"Software\Microsoft\Windows\CurrentVersion\App Paths\";
            var subkey=appPaths+Path.GetFileName(exe);
            using var present=Registry.CurrentUser.OpenSubKey(subkey);
            if(present!=null)
            {
                Report["existingAppPathSkipped"]=true;
                Save();
                Console.WriteLine("CONTROL skipped an existing App Paths registration");
                return 0;
            }
            var full="HKEY_CURRENT_USER\\"+subkey;
            void SetFixture(string path,bool extra)
            {
                using var key=Registry.CurrentUser.CreateSubKey(subkey);
                key.SetValue("",path,RegistryValueKind.String);
                if(extra)key.SetValue("Personal notes","keep");
            }
            void AssertUntouched()
            {
                var expected=Digest(Export(full));
                var check=Review();
                if(check.Warnings.Count!=0 || check.AutomaticItems.OfType<RegistryKeyJunk>().Any(k=>k.FullRegKeyPath.Equals(full,CI)) ||
                    Digest(Export(full))!=expected)throw new IOException("Unsafe registry selection.");
            }
            SetFixture(Path.Combine(Environment.SystemDirectory,"notepad.exe"),false);
            AssertUntouched();
            SetFixture(exe,true);
            AssertUntouched();
            using(var key=Registry.CurrentUser.OpenSubKey(subkey,true)) key!.DeleteValue("Personal notes");
            Report["negativeControls"]=2;
            Save();
            var positive=Review();
            var selectedKey=positive.AutomaticItems.OfType<RegistryKeyJunk>().SingleOrDefault(k=>k.FullRegKeyPath.Equals(full,CI));
            if(selectedKey==null && (target.CapturedRegistryRoot ?? target.ConfirmedInstallLocation) == null)
            {
                Report["unconfirmedLocationSkipped"]=true;
                Save();
                Console.WriteLine("CONTROL skipped unverified installation root");
                return 0;
            }
            if(selectedKey==null) {
                Report["positiveNotSelected"]=true;
                Save();
                Console.WriteLine("CONTROL skipped a synthetic App Paths entry");
                return 0;
            }
            // Windows registry names are case-insensitive. Export the exact spelling used by
            // the selected candidate so UTF-16 bytes of the .reg section header agree too.
            var original=Digest(Export(selectedKey.FullRegKeyPath));
            if(!positive.TryBeginRemoval(snapshot,[selectedKey],()=>{}))throw new IOException("Synthetic review rejected");
            positive.Process(selectedKey);
            var saved=positive.RegistryBackups.Single();
            if(selectedKey.RegKeyExists()||Digest(saved)!=original)throw new IOException("Automatic registry backup mismatch.");
            Run("reg.exe","import",saved);
            if(Digest(Export(selectedKey.FullRegKeyPath))!=original)throw new IOException("Failed backup restore test.");
            Report["positiveRestored"]=true;
            Save();
#endif
            Console.WriteLine($"RESULT engine {Build} {target.DisplayName} selected={selected.Length} keys={deletedKeys.Count} actions={review.Actions.Count}");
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
