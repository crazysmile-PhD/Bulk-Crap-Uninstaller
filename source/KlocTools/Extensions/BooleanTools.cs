/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.Windows.Forms;
using Klocman.Properties;
using Klocman.Resources;

namespace Klocman.Extensions
{
    public static class BooleanTools
    {




        public static bool ToBool(this CheckState value)
        {
            return value == CheckState.Checked;
        }




        public static CheckState ToCheckState(this bool value)
        {
            return value ? CheckState.Checked : CheckState.Unchecked;
        }




        public static CheckState ToCheckState(this bool? value)
        {
            if (!value.HasValue)
                return CheckState.Indeterminate;
            return value.Value ? CheckState.Checked : CheckState.Unchecked;
        }




        public static bool? ToNullBool(this CheckState value)
        {
            if (value == CheckState.Indeterminate)
                return null;
            return value == CheckState.Checked;
        }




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