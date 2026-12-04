/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using Klocman.Extensions;

namespace Klocman.Tools
{
    public static class ReflectionTools
    {







        public static string GetPropertyName<TProperty, TClass>(Expression<Func<TClass, TProperty>> memberLamda)
        {
            return GetPropertyInfo(memberLamda).Name;
        }








        public static PropertyInfo GetPropertyInfo<TProperty, TClass>(Expression<Func<TClass, TProperty>> memberLamda)
        {
            if (memberLamda == null)
                throw new ArgumentNullException(nameof(memberLamda));

            if (memberLamda.Body is not MemberExpression memberSelectorExpression)
                throw new ArgumentException(@"You must pass a lambda of the form: 'x => x.Property' or 'x => class.Property'", nameof(memberLamda));

            var property = memberSelectorExpression.Member as PropertyInfo;
            if (property == null)
                throw new ArgumentException(@"You must pass a lambda of the form: 'x => x.Property' or 'x => class.Property'", nameof(memberLamda));

            return property;
        }









        public static void SetPropertyValue<TClass>(TClass classInstance, Expression<Func<TClass, object>> memberLamda,
            object value)
        {
            var memberSelectorExpression = memberLamda.Body as MemberExpression;
            var property = memberSelectorExpression?.Member as PropertyInfo;
            if (property != null)
            {
                property.SetValue(classInstance, value, null);
            }
        }






        public static CompiledPropertyInfo<TInstance> CompileAccessors<TInstance>(this PropertyInfo propertyInfo)
        {
            return new CompiledPropertyInfo<TInstance>(propertyInfo);
        }







        public static IEnumerable<Type> GetTypesImplementingBase<TBase>(bool ignoreAbstract = true, bool ignoreInterfaces = true) where TBase : class
        {
            return GetTypesImplementingBase<TBase>(AppDomain.CurrentDomain.GetAssemblies(), ignoreAbstract, ignoreInterfaces);
        }








        public static IEnumerable<Type> GetTypesImplementingBase<TBase>(Assembly[] assembliesToSearch,
            bool ignoreAbstract = true, bool ignoreInterfaces = true) where TBase : class 
        {
            var baseType = typeof(TBase);
            if (baseType.IsSealed)
                throw new TypeLoadException("TBase can't be a sealed type");

            var result = assembliesToSearch.Attempt(x => x.GetTypes()).SelectMany(x => x);
            if (ignoreAbstract) result = result.Where(x => !x.IsAbstract);
            if (ignoreInterfaces) result = result.Where(x => !x.IsInterface);

            return result.Where(x => baseType.IsAssignableFrom(x));
        }
    }
}