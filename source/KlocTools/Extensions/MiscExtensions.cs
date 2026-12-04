/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;

namespace Klocman.Extensions
{
    public static class MiscExtensions
    {














        public static bool IsDefault<T>(this T value)
            where T : struct
        {
            var isDefault = value.Equals(default(T));

            return isDefault;
        }

        public static bool IsEmpty(this Guid obj)
        {
            return Guid.Empty.Equals(obj);
        }

        public static bool IsZeroOrNull(this Version obj)
        {
            return obj == null || obj.Equals(new Version(0, 0, 0, 0)) 
                || obj.Equals(new Version(0, 0, 0)) || obj.Equals(new Version(0, 0));
        }
    }
}