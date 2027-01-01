using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;

#nullable enable
namespace Klocman.Binding.Settings
{
    public class PortableSettingsProvider : SettingsProvider
    {

        private const string SettingsRootName = "Settings";
        private static readonly Lock SaveLock = new();
        private readonly string _localMachineName;

        public static string? ApplicationNameOverride { get; set; }
        public static string? AppSettingsPathOverride { get; set; }

        public override string ApplicationName
        {
            get => ApplicationNameOverride ?? AppDomain.CurrentDomain.FriendlyName;
            set { }
        }

        public PortableSettingsProvider()
        {
            _localMachineName = XmlConvert.EncodeName(Environment.MachineName);
        }

        public override void Initialize(string name, NameValueCollection config)
        {
            base.Initialize(ApplicationName, config);
        }

        public virtual string GetAppSettingsPath()
        {
            var overridePath = AppSettingsPathOverride;
            if (overridePath != null && Directory.Exists(overridePath)) return overridePath;

            return AppContext.BaseDirectory;
        }

        public virtual string GetAppSettingsFilename() => ApplicationName + ".settings";

        // SettingsBase saves the entire collection and even reading a struct can set IsDirty.
        // Keep the serialized baseline on the affected value until that instance is reloaded.
        private sealed class FallbackValue(SettingsProperty property, string initial) : SettingsPropertyValue(property)
        {
            internal string? Baseline { get; set; } = initial;
        }

        // A control can distinguish an explicit edit back to the default from a
        // read of that default. The next successful save establishes a new baseline.
        public static void SetEditedValue(ApplicationSettingsBase settings, string name, object value)
        {
            ArgumentNullException.ThrowIfNull(settings);
            settings[name] = value;
            if (settings.PropertyValues[name] is FallbackValue fallback) fallback.Baseline = null;
        }

        public static bool IsFallback(SettingsPropertyValue? value) => value is FallbackValue;

        private static XmlElement LoadSettings(string filename, out bool fallback, bool forSave = false)
        {
            fallback = false;
            var document = new XmlDocument { XmlResolver = null };
            try
            {
                using var file = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                using var reader = XmlReader.Create(file, new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    MaxCharactersInDocument = 16 * 1024 * 1024
                });
                document.Load(reader);
                if (document.DocumentElement is { Name: SettingsRootName, NamespaceURI: "" } root)
                    return root;
                throw new XmlException("Expected a Settings root element.");
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
            }
            catch (Exception ex) when (!forSave && ex is IOException or UnauthorizedAccessException or XmlException)
            {
                fallback = true;
                Console.Error.WriteLine("Could not read settings. Using defaults for this session. " + ex.Message);
            }

            document.RemoveAll();
            var newRoot = document.CreateElement(SettingsRootName);
            document.AppendChild(newRoot);
            return newRoot;
        }

        public override SettingsPropertyValueCollection GetPropertyValues(SettingsContext context, SettingsPropertyCollection collection)
        {
            ArgumentNullException.ThrowIfNull(collection);
            var root = LoadSettings(Path.Combine(GetAppSettingsPath(), GetAppSettingsFilename()), out var fallback);
            var machine = root[_localMachineName, string.Empty];
            var values = new SettingsPropertyValueCollection();
            foreach (SettingsProperty setting in collection)
            {
                var parent = IsRoaming(setting) ? root : machine;
                var text = parent?[setting.Name, string.Empty]?.InnerText ?? setting.DefaultValue?.ToString() ?? string.Empty;
                var value = fallback ? new FallbackValue(setting, text) : new SettingsPropertyValue(setting);
                value.SerializedValue = text;
                value.IsDirty = false;
                values.Add(value);
            }
            return values;
        }

        public override void SetPropertyValues(SettingsContext context, SettingsPropertyValueCollection collection)
        {
            ArgumentNullException.ThrowIfNull(collection);
            lock (SaveLock)
            {
                var filename = Path.Combine(GetAppSettingsPath(), GetAppSettingsFilename());
                var root = LoadSettings(filename, out _, forSave: true);
                var changed = false;
                List<(FallbackValue Value, string Text)>? updates = null;

                foreach (SettingsPropertyValue value in collection)
                {
                    var serialized = value.SerializedValue ?? throw new ArgumentException("The serialized value must not be null.", nameof(collection));
                    var text = serialized.ToString() ?? string.Empty;
                    if (value is FallbackValue recovered)
                    {
                        if (text == recovered.Baseline) continue;
                        (updates ??= []).Add((recovered, text));
                    }
                    changed = true;
                    var parent = IsRoaming(value.Property) ? root : GetOrCreateChild(root, _localMachineName);
                    GetOrCreateChild(parent, value.Name).InnerText = text;
                }
                if (!changed) return;

                LocalFile.Replace(filename, stream =>
                {
                    using var writer = XmlWriter.Create(stream, new XmlWriterSettings
                    {
                        Indent = true,
                        NewLineHandling = NewLineHandling.Entitize
                    });
                    root.OwnerDocument.Save(writer);
                });
                if (updates != null)
                    foreach (var (value, text) in updates) value.Baseline = text;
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
    }
}
