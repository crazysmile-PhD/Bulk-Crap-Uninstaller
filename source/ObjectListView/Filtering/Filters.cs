/*
 * Filters - Filtering on ObjectListViews
 *
 * Author: Phillip Piper
 * Date: 03/03/2010 17:00 
 *
 * Change log:
 * 2011-03-01  JPP  Added CompositeAllFilter, CompositeAnyFilter and OneOfFilter
 * v2.4.1
 * 2010-06-23  JPP  Extended TextMatchFilter to handle regular expressions and string prefix matching.
 * v2.4
 * 2010-03-03  JPP  Initial version
 *
 * TO DO:
 *
 * Copyright (C) 2010-2014 Phillip Piper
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

namespace BrightIdeasSoftware
{



    public interface IModelFilter
    {





        bool Filter(object modelObject);
    }




    public interface IListFilter
    {






        IEnumerable Filter(IEnumerable modelObjects);
    }




    public class AbstractModelFilter : IModelFilter
    {





        virtual public bool Filter(object modelObject) {
            return true;
        }
    }




    public class ModelFilter : IModelFilter
    {




        public ModelFilter(Predicate<object> predicate) {
            Predicate = predicate;
        }




        protected Predicate<object> Predicate {
            get { return predicate; }
            set { predicate = value; }
        }
        private Predicate<object> predicate;






        virtual public bool Filter(object modelObject) {
            return Predicate == null ? true : Predicate(modelObject);
        }
    }





    abstract public class CompositeFilter : IModelFilter {




        public CompositeFilter() {
        }





        public CompositeFilter(IEnumerable<IModelFilter> filters) {
            foreach (IModelFilter filter in filters) {
                if (filter != null)
                    Filters.Add(filter);
            }
        }




        public IList<IModelFilter> Filters {
            get { return filters; }
            set { filters = value; }
        }
        private IList<IModelFilter> filters = new List<IModelFilter>();




        public IEnumerable<TextMatchFilter> TextFilters {
            get {
                foreach (IModelFilter filter in Filters) {
                    if (filter is TextMatchFilter textFilter)
                        yield return textFilter;
                }
            }
        }






        virtual public bool Filter(object modelObject) {
            if (Filters == null || Filters.Count == 0)
                return true;

            return FilterObject(modelObject);
        }







        abstract public bool FilterObject(object modelObject);
    }






    public class CompositeAllFilter : CompositeFilter {





        public CompositeAllFilter(List<IModelFilter> filters)
            : base(filters) {
        }







        override public bool FilterObject(object modelObject) {
            foreach (IModelFilter filter in Filters)
                if (!filter.Filter(modelObject))
                    return false;

            return true;
        }
    }






    public class CompositeAnyFilter : CompositeFilter {





        public CompositeAnyFilter(List<IModelFilter> filters)
            : base(filters) {
        }







        override public bool FilterObject(object modelObject) {
            foreach (IModelFilter filter in Filters)
                if (filter.Filter(modelObject))
                    return true;

            return false;
        }
    }








    public class OneOfFilter : IModelFilter {





        public OneOfFilter(AspectGetterDelegate valueGetter) :
            this(valueGetter, new ArrayList()) {
        }







        public OneOfFilter(AspectGetterDelegate valueGetter, ICollection possibleValues) {
            ValueGetter = valueGetter;
            PossibleValues = new ArrayList(possibleValues);
        }





        virtual public AspectGetterDelegate ValueGetter {
            get { return valueGetter; }
            set { valueGetter = value; }
        }
        private AspectGetterDelegate valueGetter;





        virtual public IList PossibleValues {
            get { return possibleValues; }
            set { possibleValues = value; }
        }
        private IList possibleValues;






        public virtual bool Filter(object modelObject) {
            if (ValueGetter == null || PossibleValues == null || PossibleValues.Count == 0)
                return false;

            object result = ValueGetter(modelObject);
            if (result is string || result is not IEnumerable enumerable)
                return DoesValueMatch(result);

            foreach (object x in enumerable) {
                if (DoesValueMatch(x))
                    return true;
            }
            return false;
        }






        protected virtual bool DoesValueMatch(object result) {
            return PossibleValues.Contains(result);
        }
    }








    public class FlagBitSetFilter : OneOfFilter {






        public FlagBitSetFilter(AspectGetterDelegate valueGetter, ICollection possibleValues) : base(valueGetter, possibleValues) {
            ConvertPossibleValues();
        }





        public override IList PossibleValues {
            get { return base.PossibleValues; }
            set {
                base.PossibleValues = value;
                ConvertPossibleValues();
            }
        }

        private void ConvertPossibleValues() {
            possibleValuesAsUlongs = new List<UInt64>();
            foreach (object x in PossibleValues)
                possibleValuesAsUlongs.Add(Convert.ToUInt64(x));
        }






        protected override bool DoesValueMatch(object result) {
            try {
                UInt64 value = Convert.ToUInt64(result);
                foreach (ulong flag in possibleValuesAsUlongs) {
                    if ((value & flag) == flag)
                        return true;
                }
                return false;
            }
            catch (InvalidCastException) {
                return false;
            }
            catch (FormatException) {
                return false;
            }
        }

        private List<UInt64> possibleValuesAsUlongs = new();
    }




    public class AbstractListFilter : IListFilter
    {






        virtual public IEnumerable Filter(IEnumerable modelObjects) {
            return modelObjects;
        }
    }




    public class ListFilter : AbstractListFilter
    {





        public delegate IEnumerable ListFilterDelegate(IEnumerable rowObjects);





        public ListFilter(ListFilterDelegate function) {
            Function = function;
        }




        public ListFilterDelegate Function {
            get { return function; }
            set { function = value; }
        }
        private ListFilterDelegate function;






        public override IEnumerable Filter(IEnumerable modelObjects) {
            if (Function == null)
                return modelObjects;

            return Function(modelObjects);
        }
    }




    public class TailFilter : AbstractListFilter
    {



        public TailFilter() {
        }





        public TailFilter(int numberOfObjects) {
            Count = numberOfObjects;
        }





        public int Count {
            get { return count; }
            set { count = value; }
        }
        private int count;






        public override IEnumerable Filter(IEnumerable modelObjects) {
            if (Count <= 0)
                return modelObjects;

            ArrayList list = ObjectListView.EnumerableToArray(modelObjects, false);

            if (Count > list.Count)
                return list;

            object[] tail = new object[Count];
            list.CopyTo(list.Count - Count, tail, 0, Count);
            return new ArrayList(tail);
        }
    }
}