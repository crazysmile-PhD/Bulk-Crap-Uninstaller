/*
 * EditorRegistry - A registry mapping types to cell editors.
 *
 * Author: Phillip Piper
 * Date: 6-March-2011 7:53 am
 *
 * Change log:
 * 2011-03-31  JPP  - Use OLVColumn.DataType if the value to be edited is null
 * 2011-03-06  JPP  - Separated from CellEditors.cs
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
using System.Collections.Generic;
using System.Windows.Forms;
using System.Reflection;

namespace BrightIdeasSoftware {










    public delegate Control EditorCreatorDelegate(Object model, OLVColumn column, Object value);









    public class EditorRegistry {
        #region Initializing




        public EditorRegistry() {
            InitializeStandardTypes();
        }

        private void InitializeStandardTypes() {
            Register(typeof(Boolean), typeof(BooleanCellEditor));
            Register(typeof(Int16), typeof(IntUpDown));
            Register(typeof(Int32), typeof(IntUpDown));
            Register(typeof(Int64), typeof(IntUpDown));
            Register(typeof(UInt16), typeof(UintUpDown));
            Register(typeof(UInt32), typeof(UintUpDown));
            Register(typeof(UInt64), typeof(UintUpDown));
            Register(typeof(Single), typeof(FloatCellEditor));
            Register(typeof(Double), typeof(FloatCellEditor));
            Register(typeof(DateTime), delegate(Object model, OLVColumn column, Object value) {
                DateTimePicker c = new DateTimePicker();
                c.Format = DateTimePickerFormat.Short;
                return c;
            });
            Register(typeof(Boolean), delegate(Object model, OLVColumn column, Object value) {
                CheckBox c = new BooleanCellEditor2();
                c.ThreeState = column.TriStateCheckBoxes;
                return c;
            });
        }

        #endregion

        #region Registering









        public void Register(Type type, Type controlType) {
            Register(type, delegate(Object model, OLVColumn column, Object value) {
                return controlType.InvokeMember("", BindingFlags.CreateInstance, null, null, null) as Control;
            });
        }















        public void Register(Type type, EditorCreatorDelegate creator) {
            creatorMap[type] = creator;
        }






        public void RegisterDefault(EditorCreatorDelegate creator) {
            defaultCreator = creator;
        }






        public void RegisterFirstChance(EditorCreatorDelegate creator) {
            firstChanceCreator = creator;
        }






        public void Unregister(Type type) {
            if (creatorMap.ContainsKey(type))
                creatorMap.Remove(type);
        }

        #endregion

        #region Accessing











        public Control GetEditor(Object model, OLVColumn column, Object value) {
            Control editor;


            if (firstChanceCreator != null) {
                editor = firstChanceCreator(model, column, value);
                if (editor != null)
                    return editor;
            }


            Type type = value == null ? column.DataType : value.GetType();
            if (type != null && creatorMap.ContainsKey(type)) {
                editor = creatorMap[type](model, column, value);
                if (editor != null)
                    return editor;
            }


            if (value != null && value.GetType().IsEnum)
                return CreateEnumEditor(value.GetType());


            if (defaultCreator != null)
                return defaultCreator(model, column, value);

            return null;
        }





        protected Control CreateEnumEditor(Type type) {
            return new EnumCellEditor(type);
        }

        #endregion

        #region Private variables

        private EditorCreatorDelegate firstChanceCreator;
        private EditorCreatorDelegate defaultCreator;
        private Dictionary<Type, EditorCreatorDelegate> creatorMap = new();

        #endregion
    }
}
