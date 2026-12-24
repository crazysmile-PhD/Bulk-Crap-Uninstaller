/*
 * DateTimeClusteringStrategy - A strategy to cluster objects by a date time
 *
 * Author: Phillip Piper
 * Date: 30-March-2011 9:40am
 *
 * Change log:
 * 2011-03-30  JPP  - First version
 * 
 * Copyright (C) 2011-2014 Phillip Piper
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
using System.Globalization;

namespace BrightIdeasSoftware {




    [Flags]
    public enum DateTimePortion {



        Year = 0x01,
        



        Month = 0x02,
        



        Day = 0x04,
        



        Hour = 0x08,
        



        Minute = 0x10,




        Second = 0x20
    }












    public class DateTimeClusteringStrategy : ClusteringStrategy {
        #region Life and death




        public DateTimeClusteringStrategy()
            : this(DateTimePortion.Year | DateTimePortion.Month, "MMMM yyyy") {
        }






        public DateTimeClusteringStrategy(DateTimePortion portions, string format) {
            Portions = portions;
            Format = format;
        }

        #endregion

        #region Properties









        public string Format {
            get { return format;  }
            set { format = value;  }
        }
        private string format;





        public DateTimePortion Portions {
            get { return portions;  }
            set { portions = value;  }
        }
        private DateTimePortion portions = DateTimePortion.Year | DateTimePortion.Month;

        #endregion

        #region IClusterStrategy implementation






        public override object GetClusterKey(object model) {


            if (Column.GetValue(model) is not DateTime dateTime)
                return null;




            int year = ((Portions & DateTimePortion.Year) == DateTimePortion.Year) ? dateTime.Year : 1;
            int month = ((Portions & DateTimePortion.Month) == DateTimePortion.Month) ? dateTime.Month : 1;
            int day = ((Portions & DateTimePortion.Day) == DateTimePortion.Day) ? dateTime.Day : 1;
            int hour = ((Portions & DateTimePortion.Hour) == DateTimePortion.Hour) ? dateTime.Hour : 0;
            int minute = ((Portions & DateTimePortion.Minute) == DateTimePortion.Minute) ? dateTime.Minute : 0;
            int second = ((Portions & DateTimePortion.Second) == DateTimePortion.Second) ? dateTime.Second : 0;

            return new DateTime(year, month, day, hour, minute, second);
        }






        public override string GetClusterDisplayLabel(ICluster cluster) {
            DateTime? dateTime = cluster.ClusterKey as DateTime?; 

            return ApplyDisplayFormat(cluster, dateTime.HasValue ? DateToString(dateTime.Value) : NULL_LABEL);
        }






        protected virtual string DateToString(DateTime dateTime) {
            if (String.IsNullOrEmpty(Format))
                return dateTime.ToString(CultureInfo.CurrentUICulture);

            try {
                return dateTime.ToString(Format);
            }
            catch (FormatException) {
                return String.Format("Bad format string '{0}' for value '{1}'", Format, dateTime);
            }
        }
    
        #endregion
    }
}
