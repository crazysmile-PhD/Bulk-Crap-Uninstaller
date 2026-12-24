/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;
using Klocman.Extensions;
using Klocman.Tools;

namespace UninstallTools.Factory
{
    public class ApplicationUninstallerFactoryCache : IApplicationInfoCache
    {
        private readonly object _sync = new();
        private bool _retired;

        private ApplicationUninstallerFactoryCache(string filename, Dictionary<string, ApplicationUninstallerEntry> cacheData)
        {
            Filename = filename;
            Cache = cacheData;
        }

        public ApplicationUninstallerFactoryCache(string filename) : this(filename, new Dictionary<string, ApplicationUninstallerEntry>())
        {
        }

#nullable enable
        public ApplicationUninstallerEntry? TryGetCachedItem(ApplicationUninstallerEntry? notCachedEntry)
        {
            lock (_sync)
            {
                if (_retired) return null;
                var id = notCachedEntry?.GetCacheId();

                if (!string.IsNullOrEmpty(id) && Cache.TryGetValue(id, out var matchedEntry))
                    return matchedEntry;

                return null;
            }
        }

        public void TryCacheItem(ApplicationUninstallerEntry? item)
        {
            lock (_sync)
            {
                if (_retired) return;
                var id = item?.GetCacheId();
                if (!string.IsNullOrEmpty(id) && item != null)
                    Cache[id] = item;
            }
        }
#nullable restore

        private Dictionary<string, ApplicationUninstallerEntry> Cache { get; }

        public string Filename { get; set; }
        public bool SerializeIcons { get; set; }

        private static Icon DeserializeIcon(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes, false))
                return new Icon(stream);
        }

        public void Read()
        {
            lock (_sync)
            {
                if (_retired) return;
                try
                {
                    var result = ReadEntries();
                    Cache.Clear();

                    foreach (var group in result
                                          .GroupBy(x => x.Entry.GetCacheId())
                                          .Where(g => g.Key != null && g.CountEquals(1)))
                    {
                        var cacheEntry = group.Single();

                        if (SerializeIcons && cacheEntry.Icon != null)
                            cacheEntry.Entry.IconBitmap = DeserializeIcon(cacheEntry.Icon);

                        Cache.Add(group.Key, cacheEntry.Entry);
                    }
                }
                catch (Exception e)
                {
                    Console.WriteLine($@"Failed to load cache from {Filename} - {e}");
                    Cache.Clear();
                    File.Delete(Filename);
                }
            }
        }

        private List<CacheEntry> ReadEntries()
        {
            try
            {
                return SerializationTools.DeserializeFromXml<List<CacheEntry>>(Filename);
            }
            catch (InvalidOperationException)
            {
                // XmlSerializer rejects the entire cache when it encounters a retired enum name.
                // Only take this migration path for old files. Leave unrelated failures to Read.
                using var input = XmlReader.Create(Filename, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                var document = XDocument.Load(input);
                var obsolete = document.Root?.Elements(nameof(CacheEntry))
                    .Where(item => item.Element(nameof(CacheEntry.Entry))?.Element(nameof(ApplicationUninstallerEntry.UninstallerKind))?.Value == "WindowsUpdate")
                    .ToArray();
                if (obsolete == null || obsolete.Length == 0) throw;

                obsolete.Remove();
                using var reader = document.CreateReader();
                if (new XmlSerializer(typeof(List<CacheEntry>)).Deserialize(reader) is List<CacheEntry> entries)
                    return entries;
                throw;
            }
        }

        public void Save()
        {
            lock (_sync)
            {
                if (_retired) return;
                SerializationTools.SerializeToXml(Filename, Cache.Select(x => new CacheEntry(
                    x.Value,
                    SerializeIcons && x.Value.IconBitmap != null ? DrawingTools.SerializeIcon(x.Value.IconBitmap) : null))
                    .ToList());
            }
        }

        public class CacheEntry
        {
            public CacheEntry()
            {
            }

            public CacheEntry(ApplicationUninstallerEntry entry, byte[] icon)
            {
                Entry = entry;
                Icon = icon;
            }

            public ApplicationUninstallerEntry Entry { get; set; }
            public byte[] Icon { get; set; }
        }

        public void Delete()
        {
            lock (_sync)
            {
                if (_retired) return;
                DeleteContents();
            }
        }


        internal void RetireAndDelete()
        {
            lock (_sync)
            {
                if (_retired) return;
                _retired = true;
                DeleteContents();
            }
        }

        private void DeleteContents()
        {
            Cache.Clear();

            try
            {
                File.Delete(Filename);
            }
            catch
            {
                System.Threading.Thread.Sleep(50);
                File.Delete(Filename);
            }
        }
    }
}