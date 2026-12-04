/*
 * FlagClusteringStrategy - Implements a clustering strategy for a field which is a single integer 
 *                          containing an XOR'ed collection of bit flags
 *
 * Author: Phillip Piper
 * Date: 23-March-2012 8:33 am
 *
 * Change log:
 * 2012-03-23  JPP  - First version
 * 
 * Copyright (C) 2012 Phillip Piper
 *
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with this program.  If not, see <http://www.gnu.org/licenses/>.
 *
 * If you wish to use this code in a closed source application, please contact phillip.piper@gmail.com.
 */

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;

namespace BrightIdeasSoftware {





    public class FlagClusteringStrategy : ClusteringStrategy
    {
        #region Life and death





        public FlagClusteringStrategy(Type enumType) {
            if (enumType == null) throw new ArgumentNullException("enumType");
            if (!enumType.IsEnum) throw new ArgumentException("Type must be enum", "enumType");
            if (enumType.GetCustomAttributes(typeof(FlagsAttribute), false) == null) throw new ArgumentException("Type must have [Flags] attribute", "enumType");

            List<long> flags = new List<long>();
            foreach (object x in Enum.GetValues(enumType))
                flags.Add(Convert.ToInt64(x));

            List<string> flagLabels = new List<string>();
            foreach (string x in Enum.GetNames(enumType))
                flagLabels.Add(x);

            SetValues(flags.ToArray(), flagLabels.ToArray());
        }







        public FlagClusteringStrategy(long[] values, string[] labels) {
            SetValues(values, labels);
        }

        #endregion

        #region Implementation




        public long[] Values {
            get { return values; }
            private set { values = value; }
        }
        private long[] values;




        public string[] Labels {
            get { return labels; }
            private set { labels = value; }
        }
        private string[] labels;

        private void SetValues(long[] flags, string[] flagLabels) {
            if (flags == null || flags.Length == 0) throw new ArgumentNullException("flags");
            if (flagLabels == null || flagLabels.Length == 0) throw new ArgumentNullException("flagLabels");
            if (flags.Length != flagLabels.Length) throw new ArgumentException("values and labels must have the same number of entries", "flags");

            Values = flags;
            Labels = flagLabels;
        }

        #endregion

        #region Implementation of IClusteringStrategy






        public override object GetClusterKey(object model) {
            List<long> flags = new List<long>();
            try {
                long modelValue = Convert.ToInt64(Column.GetValue(model));
                foreach (long x in Values) {
                    if ((x & modelValue) == x)
                        flags.Add(x);
                }
                return flags;
            }
            catch (InvalidCastException ex) {
                System.Diagnostics.Debug.Write(ex);
                return flags;
            }
            catch (FormatException ex) {
                System.Diagnostics.Debug.Write(ex);
                return flags;
            }
        }






        public override string GetClusterDisplayLabel(ICluster cluster) {
            long clusterKeyAsUlong = Convert.ToInt64(cluster.ClusterKey);
            for (int i = 0; i < Values.Length; i++ ) {
                if (clusterKeyAsUlong == Values[i])
                    return ApplyDisplayFormat(cluster, Labels[i]);
            }
            return ApplyDisplayFormat(cluster, clusterKeyAsUlong.ToString(CultureInfo.CurrentUICulture));
        }







        public override IModelFilter CreateFilter(IList valuesChosenForFiltering) {
            return new FlagBitSetFilter(GetClusterKey, valuesChosenForFiltering);
        }

        #endregion
    }
}