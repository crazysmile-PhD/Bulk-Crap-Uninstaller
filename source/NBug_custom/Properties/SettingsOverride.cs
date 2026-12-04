// --------------------------------------------------------------------------------------------------------------------
// <copyright file="SettingsOverride.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace NBug.Properties
{
    public static class SettingsOverride
    {







        internal static bool Overridden { get; set; }







        public static void LoadCustomSettings(Stream settingsFile)
        {
            Overridden = true;

            try
            {
                NBug.Settings.LoadCustomSettings(XElement.Load(XmlReader.Create(settingsFile)));
            }
            catch (XmlException)
            {

                NBug.Settings.LoadCustomSettings(
                    XElement.Parse("<?xml version=\"1.0\" encoding=\"utf-8\" ?><configuration></configuration>"));
            }
        }







        public static void LoadCustomSettings(string settingsFilePath)
        {
            Overridden = true;

            try
            {
                NBug.Settings.LoadCustomSettings(XElement.Load(settingsFilePath));
            }
            catch (XmlException)
            {

                NBug.Settings.LoadCustomSettings(
                    XElement.Parse("<?xml version=\"1.0\" encoding=\"utf-8\" ?><configuration></configuration>"));
            }
        }

        public static void SaveCustomSettings(Stream settingsFile, bool encryptConnectionStrings)
        {
            NBug.Settings.SaveCustomSettings(settingsFile, encryptConnectionStrings);
        }

        public static void SaveCustomSettings(Stream settingsFile)
        {
            NBug.Settings.SaveCustomSettings(settingsFile, false);
        }
    }
}