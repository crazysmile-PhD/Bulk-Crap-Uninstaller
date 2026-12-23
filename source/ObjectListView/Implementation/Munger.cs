/*
 * Munger - An Interface pattern on getting and setting values from object through Reflection
 *
 * Author: Phillip Piper
 * Date: 28/11/2008 17:15 
 *
 * Change log:
 * v2.5.1
 * 2012-05-01  JPP  - Added IgnoreMissingAspects property
 * v2.5
 * 2011-05-20  JPP  - Accessing through an indexer when the target had both a integer and
 *                    a string indexer didn't work reliably.
 * v2.4.1
 * 2010-08-10  JPP  - Refactored into Munger/SimpleMunger. 3x faster!
 * v2.3
 * 2009-02-15  JPP  - Made Munger a public class
 * 2009-01-20  JPP  - Made the Munger capable of handling indexed access.
 *                    Incidentally, this removed the ugliness that the last change introduced.
 * 2009-01-18  JPP  - Handle target objects from a DataListView (normally DataRowViews)
 * v2.0
 * 2008-11-28  JPP  Initial version
 *
 * TO DO:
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
using System.Collections.Generic;
using System.Reflection;

namespace BrightIdeasSoftware
{












    public class Munger
    {
        #region Life and death




        public Munger()
        {
        }





        public Munger(String aspectName)
        {
            AspectName = aspectName;
        }

        #endregion

        #region Static utility methods










        public static bool PutProperty(object target, string propertyName, object value) {
            try {
                Munger munger = new Munger(propertyName);
                return munger.PutValue(target, value);
            }
            catch (MungerException) {







            } 

            return false;
        }













        public static bool IgnoreMissingAspects {
            get { return ignoreMissingAspects;  }
            set { ignoreMissingAspects = value;  }
        }
        private static bool ignoreMissingAspects
#if !DEBUG
            = true
#endif
            ;

        #endregion

        #region Public properties















        public string AspectName
        {
            get { return aspectName; }
            set { 
                aspectName = value;


                aspectParts = null;
            }
        }
        private string aspectName;

        #endregion


        #region Public interface







        public Object GetValue(Object target) {
            if (Parts.Count == 0)
                return null;

            try {
                return EvaluateParts(target, Parts);
            } catch (MungerException ex) {
                if (IgnoreMissingAspects) 
                    return null;
                
                return String.Format("'{0}' is not a parameter-less method, property or field of type '{1}'",
                                         ex.Munger.AspectName, ex.Target.GetType());
            }
        }








        public Object GetValueEx(Object target) {
            if (Parts.Count == 0)
                return null;

            return EvaluateParts(target, Parts);
        }



















        public bool PutValue(Object target, Object value)
        {
            if (Parts.Count == 0)
                return false;

            SimpleMunger lastPart = Parts[Parts.Count - 1];

            if (Parts.Count > 1) {
                List<SimpleMunger> parts = new List<SimpleMunger>(Parts);
                parts.RemoveAt(parts.Count - 1);
                try {
                    target = EvaluateParts(target, parts);
                } catch (MungerException ex) {
                    ReportPutValueException(ex);
                    return false;
                }
            }

            if (target != null) {
                try {
                    return lastPart.PutValue(target, value);
                } catch (MungerException ex) {
                    ReportPutValueException(ex);
                }
            }

            return false;
        }

        #endregion

        #region Implementation




        private IList<SimpleMunger> Parts {
            get {
                if (aspectParts == null)
                    aspectParts = BuildParts(AspectName);
                return aspectParts;
            }
        }
        private IList<SimpleMunger> aspectParts;






        private IList<SimpleMunger> BuildParts(string aspect) {
            List<SimpleMunger> parts = new List<SimpleMunger>();
            if (!String.IsNullOrEmpty(aspect)) {
                foreach (string part in aspect.Split('.')) {
                    parts.Add(new SimpleMunger(part.Trim()));
                }
            }
            return parts;
        }







        private object EvaluateParts(object target, IList<SimpleMunger> parts) {
            foreach (SimpleMunger part in parts) {
                if (target == null)
                    break;
                target = part.GetValue(target);
            }
            return target;
        }

        private void ReportPutValueException(MungerException ex) {

            System.Diagnostics.Debug.WriteLine("PutValue failed");
            System.Diagnostics.Debug.WriteLine(String.Format("- Culprit aspect: {0}", ex.Munger.AspectName));
            System.Diagnostics.Debug.WriteLine(String.Format("- Target: {0} of type {1}", ex.Target, ex.Target.GetType()));
            System.Diagnostics.Debug.WriteLine(String.Format("- Inner exception: {0}", ex.InnerException));
        }

        #endregion
    }







    public class SimpleMunger
    {
        #region Life and death





        public SimpleMunger(String aspectName)
        {
            this.aspectName = aspectName;
        }

        #endregion

        #region Public properties














        public string AspectName {
            get { return aspectName; }
        }
        private readonly string aspectName;

        #endregion

        #region Public interface






        public Object GetValue(Object target) {
            if (target == null)
                return null;

            ResolveName(target, AspectName, 0);

            try {
                if (resolvedPropertyInfo != null)
                    return resolvedPropertyInfo.GetValue(target, null);

                if (resolvedMethodInfo != null)
                    return resolvedMethodInfo.Invoke(target, null);

                if (resolvedFieldInfo != null)
                    return resolvedFieldInfo.GetValue(target);



                if (indexerPropertyInfo != null)
                    return indexerPropertyInfo.GetValue(target, new object[] { AspectName });
            } catch (Exception ex) {

                throw new MungerException(this, target, ex);
            }


            throw new MungerException(this, target, new MissingMethodException());
        }







        public bool PutValue(object target, object value) {
            if (target == null)
                return false;

            ResolveName(target, AspectName, 1);

            try {
                if (resolvedPropertyInfo != null) {
                    resolvedPropertyInfo.SetValue(target, value, null);
                    return true;
                }

                if (resolvedMethodInfo != null) {
                    resolvedMethodInfo.Invoke(target, new object[] { value });
                    return true;
                }

                if (resolvedFieldInfo != null) {
                    resolvedFieldInfo.SetValue(target, value);
                    return true;
                }



                if (indexerPropertyInfo != null) {
                    indexerPropertyInfo.SetValue(target, value, new object[] { AspectName });
                    return true;
                }
            } catch (Exception ex) {

                throw new MungerException(this, target, ex);
            }

            return false;
        }

        #endregion

        #region Implementation

        private void ResolveName(object target, string name, int numberMethodParameters) {

            if (cachedTargetType == target.GetType() && cachedName == name && cachedNumberParameters == numberMethodParameters)
                return;

            cachedTargetType = target.GetType();
            cachedName = name;
            cachedNumberParameters = numberMethodParameters;

            resolvedFieldInfo = null;
            resolvedPropertyInfo = null;
            resolvedMethodInfo = null;
            indexerPropertyInfo = null;

            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance ;

            foreach (PropertyInfo pinfo in target.GetType().GetProperties(flags)) {
                if (pinfo.Name == name) {
                    resolvedPropertyInfo = pinfo;
                    return;
                }
                


                if (indexerPropertyInfo == null && pinfo.Name == "Item") {
                    ParameterInfo[] par = pinfo.GetGetMethod().GetParameters();
                    if (par.Length > 0) {
                         Type parameterType = par[0].ParameterType;
                         if (parameterType == typeof(string) || parameterType == typeof(object))
                              indexerPropertyInfo = pinfo;
                    }
                }
            }

            foreach (FieldInfo info in target.GetType().GetFields(flags)) {
                if (info.Name == name) {
                    resolvedFieldInfo = info;
                    return;
                }
            }

            foreach (MethodInfo info in target.GetType().GetMethods(flags)) {
                if (info.Name == name && info.GetParameters().Length == numberMethodParameters) {
                    resolvedMethodInfo = info;
                    return;
                }
            }
        }

        private Type cachedTargetType;
        private string cachedName;
        private int cachedNumberParameters;

        private FieldInfo resolvedFieldInfo;
        private PropertyInfo resolvedPropertyInfo;
        private MethodInfo resolvedMethodInfo;
        private PropertyInfo indexerPropertyInfo;
        
        #endregion
    }




    public class MungerException : ApplicationException
    {






        public MungerException(SimpleMunger munger, object target, Exception ex)
            : base("Munger failed", ex) {
            this.munger = munger;
            this.target = target;
        }




        public SimpleMunger Munger {
            get { return munger; }
        }
        private readonly SimpleMunger munger;




        public object Target {
            get { return target; }
        }
        private readonly object target;
    }









































}
