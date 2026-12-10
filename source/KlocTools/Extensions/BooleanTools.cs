/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using Klocman.Properties;
using Klocman.Resources;

namespace Klocman.Extensions
{
    public static class BooleanTools
    {




        public static string ToYesNo(this bool value)
        {
            return value ? Localisation.Yes : Localisation.No;
        }





        public static string ToYesNo(this bool? value)
        {
            return value.HasValue ? value.Value.ToYesNo() : CommonStrings.Unknown;
        }
    }
}