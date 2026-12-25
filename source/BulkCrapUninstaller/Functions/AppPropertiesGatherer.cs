/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Extensions;
using Klocman.IO;
using UninstallTools;
using Labels = Klocman.Properties.Localisation;

namespace BulkCrapUninstaller.Functions;

internal enum InfoType { Invalid, Overview, FileInfo, Certificate, Registry }

internal static class AppPropertiesGatherer
{
    internal static DataTable GetInfo(ApplicationUninstallerEntry entry, InfoType infoType)
    {
        var table = new DataTable { Locale = CultureInfo.CurrentCulture };
        table.Columns.Add(Localisable.PropertiesWindow_Table_Name, typeof(string));
        table.Columns.Add(Localisable.PropertiesWindow_Table_Value, typeof(string));
        try
        {
            switch (infoType)
            {
                case InfoType.Overview:
                    foreach (var property in ApplicationProperty.All)
                        if (property.InOverview) Add(table, property.DisplayName, property.Read(entry));
                    break;
                case InfoType.FileInfo:
                    AddFile(table, entry);
                    break;
                case InfoType.Registry:
                    AddRegistry(table, entry);
                    break;
                case InfoType.Certificate:
                    AddCertificate(table, entry.GetCertificate());
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(infoType));
            }
        }
        catch (Exception ex) when (ExternalFailure.Windows(ex) ||
                                   ex is CryptographicException or NotSupportedException or InvalidOperationException)
        {
            AddError(table, ex.Message);
        }
        return table;
    }

    private static void Add(DataTable table, string name, object? value)
    {
        var text = value switch
        {
            null => null,
            Guid guid when guid == Guid.Empty => null,
            DateTime date when date == default => null,
            DateTime date when date.TimeOfDay == TimeSpan.Zero => date.ToShortDateString(),
            bool flag => flag.ToYesNo(),
            Enum item => item.GetLocalisedName(),
            byte[] bytes => Convert.ToHexString(bytes),
            ICollection items => string.Join(" | ", items.Cast<object>()),
            _ => value.ToString()
        };
        if (!string.IsNullOrEmpty(text)) table.Rows.Add(name, text);
    }

    private static void AddError(DataTable table, string message) =>
        table.Rows.Add(Localisable.PropertiesWindow_Table_Error, message);

    private static void AddRegistry(DataTable table, ApplicationUninstallerEntry entry)
    {
        using var key = entry.IsRegistered ? entry.OpenRegKey() : null;
        if (key == null)
        {
            AddError(table, Localisable.PropertiesWindow_Table_ErrorMissingRegistry);
            return;
        }
        foreach (var name in key.GetValueNames())
            Add(table, name, key.GetValue(name, null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames));
    }

    private static void AddFile(DataTable table, ApplicationUninstallerEntry entry)
    {
        var path = entry.UninstallerFullFilename;
        if (entry.UninstallerKind == UninstallerType.Msiexec)
        {
            AddError(table, Localisable.PropertiesWindow_Table_ErrorMsi);
            return;
        }
        if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) || path.Contains('\0', StringComparison.Ordinal))
        {
            AddError(table, Localisable.PropertiesWindow_Table_ErrorMissingUninstaller);
            return;
        }

        var file = new FileInfo(path);
        if (!file.Exists)
        {
            AddError(table, Localisable.PropertiesWindow_Table_ErrorDoesntExist);
            return;
        }
        Add(table, Labels.FileInfo_CreationTime, file.CreationTime);
        Add(table, Labels.FileInfo_LastAccessTime, file.LastAccessTime);
        Add(table, Labels.FileInfo_LastWriteTime, file.LastWriteTime);
        Add(table, Labels.FileInfo_Attributes, file.Attributes);
        Add(table, Labels.FileInfo_IsReadOnly, file.IsReadOnly);
        Add(table, Labels.FileInfo_FullName, file.FullName);
        Add(table, Labels.FileInfo_FileName, file.Name);
        Add(table, Labels.FileInfo_Size, FileSize.FromBytes(file.Length));
        Add(table, Labels.FileInfo_Directory, file.DirectoryName);
        Add(table, Labels.FileInfo_Exists, file.Exists);

        var version = FileVersionInfo.GetVersionInfo(file.FullName);
        Add(table, Labels.FileInfo_Comments, version.Comments);
        Add(table, Labels.FileInfo_CompanyName, version.CompanyName);
        Add(table, Labels.FileInfo_FileDescription, version.FileDescription);
        Add(table, Labels.FileInfo_FileVersion, version.FileVersion);
        Add(table, Labels.FileInfo_InternalName, version.InternalName);
        Add(table, Labels.FileInfo_Language, version.Language);
        Add(table, Labels.FileInfo_LegalCopyright, version.LegalCopyright);
        Add(table, Labels.FileInfo_LegalTrademarks, version.LegalTrademarks);
        Add(table, Labels.FileInfo_OriginalFilename, version.OriginalFilename);
        Add(table, Labels.FileInfo_ProductName, version.ProductName);
        Add(table, Labels.FileInfo_ProductVersion, version.ProductVersion);
    }

    private static void AddCertificate(DataTable table, X509Certificate2? cert)
    {
        if (cert == null)
        {
            AddError(table, Localisable.PropertiesWindow_Table_ErrorNoCertificate);
            return;
        }

        static string? Label(Oid? id) => id?.FriendlyName ?? id?.Value;
        Add(table, Localisable.LocalizedX509Certificate2_Archived, cert.Archived);
        Add(table, Localisable.LocalizedX509Certificate2_Extensions,
            string.Join(", ", cert.Extensions.Cast<X509Extension>().Select(x => Label(x.Oid))));
        Add(table, Localisable.LocalizedX509Certificate2_FriendlyName, cert.FriendlyName);
        Add(table, Localisable.LocalizedX509Certificate2_Issuer, cert.Issuer);
        Add(table, Localisable.LocalizedX509Certificate2_IssuerName, cert.IssuerName.Format(false));
        Add(table, Localisable.LocalizedX509Certificate2_NotAfter, cert.NotAfter);
        Add(table, Localisable.LocalizedX509Certificate2_NotBefore, cert.NotBefore);
        Add(table, Localisable.LocalizedX509Certificate2_PublicKey, Label(cert.PublicKey.Oid));
        Add(table, Localisable.LocalizedX509Certificate2_RawData, Convert.ToHexString(cert.RawDataMemory.Span));
        Add(table, Localisable.LocalizedX509Certificate2_SerialNumber, cert.SerialNumber);
        Add(table, Localisable.LocalizedX509Certificate2_SignatureAlgorithm, Label(cert.SignatureAlgorithm));
        Add(table, Localisable.LocalizedX509Certificate2_Subject, cert.Subject);
        Add(table, Localisable.LocalizedX509Certificate2_SubjectName, cert.SubjectName.Format(false));
        Add(table, Localisable.LocalizedX509Certificate2_Thumbprint, cert.Thumbprint);
        Add(table, Localisable.LocalizedX509Certificate2_Version, cert.Version);
    }
}
