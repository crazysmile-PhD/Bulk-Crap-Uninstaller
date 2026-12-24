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
    internal static class ReflectionTools
    {
        public static CompiledPropertyInfo<TInstance> CompileAccessors<TInstance>(this PropertyInfo propertyInfo)
        {
            return new CompiledPropertyInfo<TInstance>(propertyInfo);
        }
    }
}
