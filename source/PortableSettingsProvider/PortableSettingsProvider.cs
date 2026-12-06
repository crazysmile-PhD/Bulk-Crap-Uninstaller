using System;
using System.Collections;
using System.Collections.Specialized;
using System.Configuration;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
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
        
        public static string? ApplicationNameOverride { get; set; }
        public override string ApplicationName
        {
            get => ApplicationNameOverride ?? Path.GetFileNameWithoutExtension(Application.ExecutablePath) ?? throw new InvalidOperationException("Application executable path is unavailable.");
            set { }
        }

        private XmlDocument? _settingsXml;
        private XmlNode? _settingsRootNode;
        private readonly string _localMachineName;

        public PortableSettingsProvider()
        {
            var machineName = Environment.MachineName;
            if (string.IsNullOrEmpty(machineName))
                machineName = $"{Environment.UserDomainName}-{Environment.UserName}";
            _localMachineName = XmlConvert.EncodeName(machineName);
        }

        private XmlDocument SettingsXml
        {
            get
            {


                if (_settingsXml == null)
                {
                    _settingsXml = new XmlDocument();

                    try
                    {
                        _settingsXml.Load(Path.Combine(GetAppSettingsPath(), GetAppSettingsFilename()));

                        if (_settingsXml.SelectSingleNode(SettingsRootName) == null)
                            throw new InvalidDataException("Invalid config file");
                    }
                    catch (Exception)
                    {

                        _settingsXml.RemoveAll();
                        var dec = _settingsXml.CreateXmlDeclaration("1.0", "utf-8", string.Empty);
                        _settingsXml.AppendChild(dec);

                        var nodeRoot = _settingsXml.CreateNode(XmlNodeType.Element, SettingsRootName, "");
                        _settingsXml.AppendChild(nodeRoot);
                    }
                }

                return _settingsXml;
            }
        }

        private XmlNode SettingsRootNode
        {
            get
            {
                if (_settingsRootNode == null)
                    _settingsRootNode = SettingsXml.SelectSingleNode(SettingsRootName) ?? throw new InvalidOperationException("Settings root node is missing.");
                return _settingsRootNode;
            }
        }

        [SuppressMessage("Naming", "CA1725:Parameter names should match base declaration", Justification = "Preserve named argument compatibility for existing callers.")]
        public override void Initialize(string name, NameValueCollection col)
        {
            base.Initialize(ApplicationName, col);
        }
        public static string? AppSettingsPathOverride { get; set; }
        public virtual string GetAppSettingsPath()
        {
            var overridePath = AppSettingsPathOverride;
            if (overridePath != null && Directory.Exists(overridePath)) return overridePath;

            var fi = new FileInfo(Application.ExecutablePath);
            return fi.DirectoryName ?? throw new InvalidOperationException("Application executable directory is unavailable.");
        }

        public virtual string GetAppSettingsFilename()
        {

            return ApplicationName + ".settings";
        }

        [SuppressMessage("Naming", "CA1725:Parameter names should match base declaration", Justification = "Preserve named argument compatibility for existing callers.")]
        public override void SetPropertyValues(SettingsContext context, SettingsPropertyValueCollection propvals)
        {
            ArgumentNullException.ThrowIfNull(propvals);
            foreach (SettingsPropertyValue propval in propvals)
            {
                SetValue(propval);
            }

            try
            {
                SettingsXml.Save(Path.Combine(GetAppSettingsPath(), GetAppSettingsFilename()));
            }
            catch (Exception ex)
            {
                Console.WriteLine("Failed to save settings - " + ex);
            }
        }

        [SuppressMessage("Naming", "CA1725:Parameter names should match base declaration", Justification = "Preserve named argument compatibility for existing callers.")]
        public override SettingsPropertyValueCollection GetPropertyValues(SettingsContext context,
            SettingsPropertyCollection props)
        {
            ArgumentNullException.ThrowIfNull(props);

            var values = new SettingsPropertyValueCollection();



            foreach (SettingsProperty setting in props)
            {
                var value = new SettingsPropertyValue(setting);
                value.IsDirty = false;
                value.SerializedValue = GetValue(setting);
                values.Add(value);
            }
            return values;
        }

        private string GetValue(SettingsProperty setting)
        {
            try
            {
                if (IsRoaming(setting))
                {
                    return SettingsXml.SelectSingleNode(SettingsRootName + "/" + setting.Name)?.InnerText
                           ?? GetDefaultValue(setting);
                }

                return SettingsXml.SelectSingleNode(SettingsRootName + "/" + _localMachineName
                                                    + "/" + setting.Name)?.InnerText ?? GetDefaultValue(setting);
            }
            catch (Exception)
            {
                return GetDefaultValue(setting);
            }
        }

        private static string GetDefaultValue(SettingsProperty setting)
        {
            return setting.DefaultValue?.ToString() ?? string.Empty;
        }

        private void SetValue(SettingsPropertyValue propVal)
        {
            if (propVal == null)
                throw new ArgumentNullException(nameof(propVal));
            if (propVal.SerializedValue == null)
                throw new ArgumentException("The serialized value must not be null.", nameof(propVal));

            XmlElement? settingNode;




            try
            {
                if (IsRoaming(propVal.Property))
                {
                    settingNode = (XmlElement?)SettingsXml.SelectSingleNode(
                        SettingsRootName + "/" + propVal.Name);
                }
                else
                {
                    settingNode = (XmlElement?)SettingsXml.SelectSingleNode(
                        SettingsRootName + "/" + _localMachineName + "/" + propVal.Name);
                }
            }
            catch (Exception)
            {
                settingNode = null;
            }

            if (settingNode != null)
            {
                settingNode.InnerText = propVal.SerializedValue.ToString() ?? string.Empty;
            }
            else
            {
                if (IsRoaming(propVal.Property))
                {
                    CreateRoamingValue(propVal);
                }
                else
                {
                    CreateLocalValue(propVal);
                }
            }
        }





        private void CreateLocalValue(SettingsPropertyValue propVal)
        {
            XmlElement? machineNode;
            try
            {
                machineNode = (XmlElement?)SettingsXml.SelectSingleNode(
                    SettingsRootName + "/" + _localMachineName);
            }
            catch (Exception)
            {
                machineNode = SettingsXml.CreateElement(_localMachineName);
                SettingsRootNode.AppendChild(machineNode);
            }

            if (machineNode == null)
            {
                machineNode = SettingsXml.CreateElement(_localMachineName);
                SettingsRootNode.AppendChild(machineNode);
            }

            var settingNode = SettingsXml.CreateElement(propVal.Name);
            settingNode.InnerText = propVal.SerializedValue?.ToString() ?? string.Empty;
            machineNode.AppendChild(settingNode);
        }




        private void CreateRoamingValue(SettingsPropertyValue propVal)
        {
            var serializedValue = propVal.SerializedValue;
            if (serializedValue != null)
            {
                var settingNode = SettingsXml.CreateElement(propVal.Name);
                settingNode.InnerText = serializedValue.ToString() ?? string.Empty;
                SettingsRootNode.AppendChild(settingNode);
            }
        }




        private static bool IsRoaming(SettingsProperty prop)
        {
            try
            {
                return prop.Attributes.Cast<DictionaryEntry>().Select(x => x.Value)
                    .OfType<SettingsManageabilityAttribute>()
                    .Any(x => x.Manageability == SettingsManageability.Roaming);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
