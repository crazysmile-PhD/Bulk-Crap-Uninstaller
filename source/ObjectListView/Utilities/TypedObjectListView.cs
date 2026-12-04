/*
 * TypedObjectListView - A wrapper around an ObjectListView that provides type-safe delegates.
 *
 * Author: Phillip Piper
 * Date: 27/09/2008 9:15 AM
 *
 * Change log:
 * v2.6
 * 2012-10-26   JPP  - Handle rare case where a null model object was passed into aspect getters.
 * v2.3
 * 2009-03-31   JPP  - Added Objects property
 * 2008-11-26   JPP  - Added tool tip getting methods
 * 2008-11-05   JPP  - Added CheckState handling methods
 * 2008-10-24   JPP  - Generate dynamic methods MkII. This one handles value types
 * 2008-10-21   JPP  - Generate dynamic methods
 * 2008-09-27   JPP  - Separated from ObjectListView.cs
 * 
 * Copyright (C) 2006-2014 Phillip Piper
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
using System.Windows.Forms;
using System.Reflection;
using System.Reflection.Emit;

namespace BrightIdeasSoftware
{





























    public class TypedObjectListView<T> where T : class
    {




        public TypedObjectListView(ObjectListView olv) {
            this.olv = olv;
        }








        public virtual T CheckedObject {
            get { return (T)olv.CheckedObject; }
        }




        public virtual IList<T> CheckedObjects {
            get {
                IList checkedObjects = olv.CheckedObjects;
                List<T> objects = new List<T>(checkedObjects.Count);
                foreach (object x in checkedObjects)
                    objects.Add((T)x);

                return objects;
            }
            set { olv.CheckedObjects = (IList)value; }
        }




        public virtual ObjectListView ListView {
            get { return olv; }
            set { olv = value; }
        }
        private ObjectListView olv;




        public virtual IList<T> Objects {
            get {
                List<T> objects = new List<T>(olv.GetItemCount());
                for (int i = 0; i < olv.GetItemCount(); i++)
                    objects.Add(GetModelObject(i));

                return objects;
            }
            set { olv.SetObjects(value); }
        }





        public virtual T SelectedObject {
            get { return (T)olv.SelectedObject; }
            set { olv.SelectedObject = value; }
        }




        public virtual IList<T> SelectedObjects {
            get {
                List<T> objects = new List<T>(olv.SelectedIndices.Count);
                foreach (int index in olv.SelectedIndices)
                    objects.Add((T)olv.GetModelObject(index));

                return objects;
            }
            set { olv.SelectedObjects = (IList)value; }
        }









        public virtual TypedColumn<T> GetColumn(int i) {
            return new TypedColumn<T>(olv.GetColumn(i));
        }






        public virtual TypedColumn<T> GetColumn(string name) {
            return new TypedColumn<T>(olv.GetColumn(name));
        }






        public virtual T GetModelObject(int index) {
            return (T)olv.GetModelObject(index);
        }









        public delegate CheckState TypedCheckStateGetterDelegate(T rowObject);




        public virtual TypedCheckStateGetterDelegate CheckStateGetter {
            get { return checkStateGetter; }
            set {
                checkStateGetter = value;
                if (value == null)
                    olv.CheckStateGetter = null;
                else
                    olv.CheckStateGetter = delegate(object x) {
                        return checkStateGetter((T)x);
                    };
            }
        }
        private TypedCheckStateGetterDelegate checkStateGetter;






        public delegate bool TypedBooleanCheckStateGetterDelegate(T rowObject);




        public virtual TypedBooleanCheckStateGetterDelegate BooleanCheckStateGetter {
            set {
                if (value == null)
                    olv.BooleanCheckStateGetter = null;
                else
                    olv.BooleanCheckStateGetter = delegate(object x) {
                        return value((T)x);
                    };
            }
        }







        public delegate CheckState TypedCheckStatePutterDelegate(T rowObject, CheckState newValue);




        public virtual TypedCheckStatePutterDelegate CheckStatePutter {
            get { return checkStatePutter; }
            set {
                checkStatePutter = value;
                if (value == null)
                    olv.CheckStatePutter = null;
                else
                    olv.CheckStatePutter = delegate(object x, CheckState newValue) {
                        return checkStatePutter((T)x, newValue);
                    };
            }
        }
        private TypedCheckStatePutterDelegate checkStatePutter;







        public delegate bool TypedBooleanCheckStatePutterDelegate(T rowObject, bool newValue);




        public virtual TypedBooleanCheckStatePutterDelegate BooleanCheckStatePutter {
            set {
                if (value == null)
                    olv.BooleanCheckStatePutter = null;
                else
                    olv.BooleanCheckStatePutter = delegate(object x, bool newValue) {
                        return value((T)x, newValue);
                    };
            }
        }







        public delegate String TypedCellToolTipGetterDelegate(OLVColumn column, T modelObject);




        public virtual TypedCellToolTipGetterDelegate CellToolTipGetter {
            set {
                if (value == null)
                    olv.CellToolTipGetter = null;
                else
                    olv.CellToolTipGetter = delegate(OLVColumn col, Object x) {
                        return value(col, (T)x);
                    };
            }
        }




        public virtual HeaderToolTipGetterDelegate HeaderToolTipGetter {
            get { return olv.HeaderToolTipGetter; }
            set { olv.HeaderToolTipGetter = value; }
        }







        public virtual void GenerateAspectGetters() {
            for (int i = 0; i < ListView.Columns.Count; i++)
                GetColumn(i).GenerateAspectGetter();
        }
    }





    public class TypedColumn<T> where T : class
    {




        public TypedColumn(OLVColumn column) {
            this.column = column;
        }
        private OLVColumn column;






        public delegate Object TypedAspectGetterDelegate(T rowObject);






        public delegate void TypedAspectPutterDelegate(T rowObject, Object newValue);






        public delegate Object TypedGroupKeyGetterDelegate(T rowObject);






        public delegate Object TypedImageGetterDelegate(T rowObject);




        public TypedAspectGetterDelegate AspectGetter {
            get { return aspectGetter; }
            set {
                aspectGetter = value;
                if (value == null)
                    column.AspectGetter = null;
                else
                    column.AspectGetter = delegate(object x) {
                        return x == null ? null : aspectGetter((T)x);
                    };
            }
        }
        private TypedAspectGetterDelegate aspectGetter;




        public TypedAspectPutterDelegate AspectPutter {
            get { return aspectPutter; }
            set {
                aspectPutter = value;
                if (value == null)
                    column.AspectPutter = null;
                else
                    column.AspectPutter = delegate(object x, object newValue) {
                        aspectPutter((T)x, newValue);
                    };
            }
        }
        private TypedAspectPutterDelegate aspectPutter;




        public TypedImageGetterDelegate ImageGetter {
            get { return imageGetter; }
            set {
                imageGetter = value;
                if (value == null)
                    column.ImageGetter = null;
                else
                    column.ImageGetter = delegate(object x) {
                        return imageGetter((T)x);
                    };
            }
        }
        private TypedImageGetterDelegate imageGetter;




        public TypedGroupKeyGetterDelegate GroupKeyGetter {
            get { return groupKeyGetter; }
            set {
                groupKeyGetter = value;
                if (value == null)
                    column.GroupKeyGetter = null;
                else
                    column.GroupKeyGetter = delegate(object x) {
                        return groupKeyGetter((T)x);
                    };
            }
        }
        private TypedGroupKeyGetterDelegate groupKeyGetter;

        #region Dynamic methods


















        public void GenerateAspectGetter() {
            if (!String.IsNullOrEmpty(column.AspectName))
                AspectGetter = GenerateAspectGetter(typeof(T), column.AspectName);
        }









        private TypedAspectGetterDelegate GenerateAspectGetter(Type type, string path) {
            DynamicMethod getter = new DynamicMethod(String.Empty,
                typeof(Object), new Type[] { type }, type, true);
            GenerateIL(type, path, getter.GetILGenerator());
            return (TypedAspectGetterDelegate)getter.CreateDelegate(typeof(TypedAspectGetterDelegate));
        }







        private void GenerateIL(Type type, string path, ILGenerator il) {

            il.Emit(OpCodes.Ldarg_0);


            string[] parts = path.Split('.');
            for (int i = 0; i < parts.Length; i++) {
                type = GeneratePart(il, type, parts[i], (i == parts.Length - 1));
                if (type == null)
                    break;
            }



            if (type != null && type.IsValueType && !typeof(T).IsValueType)
                il.Emit(OpCodes.Box, type);

            il.Emit(OpCodes.Ret);
        }

        private Type GeneratePart(ILGenerator il, Type type, string pathPart, bool isLastPart) {



            List<MemberInfo> infos = new List<MemberInfo>(type.GetMember(pathPart));
            MemberInfo info = infos.Find(delegate(MemberInfo x) {
                if (x.MemberType == MemberTypes.Field || x.MemberType == MemberTypes.Property)
                    return true;
                if (x.MemberType == MemberTypes.Method)
                    return ((MethodInfo)x).GetParameters().Length == 0;
                else
                    return false;
            });


            if (info == null) {
                il.Emit(OpCodes.Pop);
                if (Munger.IgnoreMissingAspects)
                    il.Emit(OpCodes.Ldnull);
                else
                    il.Emit(OpCodes.Ldstr, String.Format("'{0}' is not a parameter-less method, property or field of type '{1}'", pathPart, type.FullName));
                return null;
            }



            Type resultType = null;
            switch (info.MemberType) {
                case MemberTypes.Method:
                    MethodInfo mi = (MethodInfo)info;
                    if (mi.IsVirtual)
                        il.Emit(OpCodes.Callvirt, mi);
                    else
                        il.Emit(OpCodes.Call, mi);
                    resultType = mi.ReturnType;
                    break;
                case MemberTypes.Property:
                    PropertyInfo pi = (PropertyInfo)info;
                    il.Emit(OpCodes.Call, pi.GetGetMethod());
                    resultType = pi.PropertyType;
                    break;
                case MemberTypes.Field:
                    FieldInfo fi = (FieldInfo)info;
                    il.Emit(OpCodes.Ldfld, fi);
                    resultType = fi.FieldType;
                    break;
            }



            if (resultType.IsValueType && !isLastPart) {
                LocalBuilder lb = il.DeclareLocal(resultType);
                il.Emit(OpCodes.Stloc, lb);
                il.Emit(OpCodes.Ldloca, lb);
            }

            return resultType;
        }

        #endregion
    }
}
