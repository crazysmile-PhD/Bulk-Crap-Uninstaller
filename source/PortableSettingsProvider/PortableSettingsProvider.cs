using System;
using System.Collections.Specialized;
using System.Configuration;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Xml;

#nullable enable
namespace PortableSettingsProvider
{
    /// <summary>
    /// License: The Code Project Open License (CPOL) 1.02
    /// 18 Oct 2007 - CodeChimp - Public VB release
    /// Mar 26, 2016 - HakanL - Converted project to C#, cleanup
    /// 2010-2018 - Marcin Szeniak - Bugfixes, cleanup, improvements
    /// </summary>
    // The name is part of the settings provider type used by existing configurations.
#pragma warning disable CA1724
    public class PortableSettingsProvider : SettingsProvider
#pragma warning restore CA1724
    {

        private const string SettingsRootName = "Settings";
        private static readonly Lock SaveLock = new();
        private readonly string _localMachineName;

        public static string? ApplicationNameOverride { get; set; }
        public static string? AppSettingsPathOverride { get; set; }

        public override string ApplicationName
        {
            get => ApplicationNameOverride ?? Path.GetFileNameWithoutExtension(Application.ExecutablePath) ?? throw new InvalidOperationException("Application executable path is unavailable.");
            set { }
        }

        public PortableSettingsProvider()
        {
            var machineName = Environment.MachineName;
            if (string.IsNullOrEmpty(machineName))
                machineName = $"{Environment.UserDomainName}-{Environment.UserName}";
            _localMachineName = XmlConvert.EncodeName(machineName);
        }

        [SuppressMessage("Naming", "CA1725:Parameter names should match base declaration", Justification = "Preserve named argument compatibility for existing callers.")]
        public override void Initialize(string name, NameValueCollection col)
        {
            base.Initialize(ApplicationName, col);
        }

        public virtual string GetAppSettingsPath()
        {
            var overridePath = AppSettingsPathOverride;
            if (overridePath != null && Directory.Exists(overridePath)) return overridePath;

            var fi = new FileInfo(Application.ExecutablePath);
            return fi.DirectoryName ?? throw new InvalidOperationException("Application executable directory is unavailable.");
        }

        public virtual string GetAppSettingsFilename() => ApplicationName + ".settings";

        private static XmlElement? LoadSettings(string filename)
        {
            var document = new XmlDocument { XmlResolver = null };
            try
            {
                using var file = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                document.Load(file);
                if (document.DocumentElement is { Name: SettingsRootName, NamespaceURI: "" } root)
                    return root;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or XmlException)
            {
                // Missing and malformed settings start with defaults.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.WriteLine("Failed to load settings - " + ex);
                return null;
            }

            document.RemoveAll();
            var newRoot = document.CreateElement(SettingsRootName);
            document.AppendChild(newRoot);
            return newRoot;
        }

        [SuppressMessage("Naming", "CA1725:Parameter names should match base declaration", Justification = "Preserve named argument compatibility for existing callers.")]
        public override SettingsPropertyValueCollection GetPropertyValues(SettingsContext context, SettingsPropertyCollection props)
        {
            ArgumentNullException.ThrowIfNull(props);
            var root = LoadSettings(Path.Combine(GetAppSettingsPath(), GetAppSettingsFilename()));
            var machine = root?[_localMachineName, string.Empty];
            var values = new SettingsPropertyValueCollection();
            foreach (SettingsProperty setting in props)
            {
                var parent = IsRoaming(setting) ? root : machine;
                values.Add(new SettingsPropertyValue(setting)
                {
                    IsDirty = false,
                    SerializedValue = parent?[setting.Name, string.Empty]?.InnerText ?? setting.DefaultValue?.ToString() ?? string.Empty
                });
            }
            return values;
        }

        [SuppressMessage("Naming", "CA1725:Parameter names should match base declaration", Justification = "Preserve named argument compatibility for existing callers.")]
        public override void SetPropertyValues(SettingsContext context, SettingsPropertyValueCollection propvals)
        {
            ArgumentNullException.ThrowIfNull(propvals);
            lock (SaveLock)
            {
                var filename = Path.Combine(GetAppSettingsPath(), GetAppSettingsFilename());
                var root = LoadSettings(filename);
                if (root == null) return;

                foreach (SettingsPropertyValue value in propvals)
                {
                    var serialized = value.SerializedValue ?? throw new ArgumentException("The serialized value must not be null.", nameof(propvals));
                    var parent = IsRoaming(value.Property) ? root : GetOrCreateChild(root, _localMachineName);
                    GetOrCreateChild(parent, value.Name).InnerText = serialized.ToString() ?? string.Empty;
                }

                try { SaveSettings(root.OwnerDocument, filename); }
                catch (Exception ex) { Console.WriteLine("Failed to save settings - " + ex); }
            }
        }

        private static bool IsRoaming(SettingsProperty property) =>
            property.Attributes?.Values.OfType<SettingsManageabilityAttribute>()
                .Any(attribute => attribute.Manageability == SettingsManageability.Roaming) == true;

        private static XmlElement GetOrCreateChild(XmlElement parent, string name)
        {
            if (parent[name, string.Empty] is { } existing) return existing;
            var child = parent.OwnerDocument.CreateElement(name);
            parent.AppendChild(child);
            return child;
        }

        private static void SaveSettings(XmlDocument document, string filename)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(filename))!;
            var tempPath = Path.Combine(directory, Path.GetRandomFileName());
            var temp = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (temp)
                {
                    using var writer = XmlWriter.Create(temp, new XmlWriterSettings { Indent = true, NewLineHandling = NewLineHandling.Entitize });
                    document.Save(writer);
                }

                if (!File.Exists(filename))
                {
                    File.Move(tempPath, filename);
                    return;
                }

                var backupPath = tempPath + ".bak";
                try { File.Replace(tempPath, filename, backupPath); }
                catch (IOException) when (File.Exists(backupPath) && !File.Exists(filename))
                {
                    // Windows can move the original aside before the replacement rename fails.
                    File.Move(backupPath, filename);
                    throw;
                }
                File.Delete(backupPath);
            }
            catch
            {
                File.Delete(tempPath);
                throw;
            }
        }
    }
}
