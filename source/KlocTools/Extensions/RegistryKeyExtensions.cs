/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Klocman.Extensions
{
    public static class RegistryKeyExtensions
    {



        public static string GetKeyName(this RegistryKey obj)
        {
            return obj.Name.Substring(obj.Name.LastIndexOf('\\') + 1);
        }




        public static IEnumerable<RegistryKey> GetSubKeys(this RegistryKey obj, bool writable)
        {
            if (obj == null)
                throw new NullReferenceException();

            return obj.GetSubKeyNames().Select(x => obj.OpenSubKey(x, writable));
        }
        
        public static IEnumerable<string> TryGetValueNames(this RegistryKey key)
        {
            try
            {
                return key.GetValueNames();
            }
            catch (IOException)
            {
                return Enumerable.Empty<string>();
            }
        }





        public static string GetStringSafe(this RegistryKey key, string valueName)
        {
            var v = key.GetValue(valueName, null, RegistryValueOptions.None)?.ToString();

            if (string.IsNullOrEmpty(v)) return v;



            var ni = v.IndexOf('\0');
            if (ni >= 0)
                v = v.Substring(0, ni);


            return v.SafeNormalize();
        }
    }
}