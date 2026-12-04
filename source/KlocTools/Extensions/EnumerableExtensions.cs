/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;

namespace Klocman.Extensions
{
    public static class EnumerableExtensions
    {









        public static IEnumerable<TDisp> Using<T, TDisp>(this IEnumerable<T> baseEnumerable,
            Func<T, TDisp> disposableGetter) where TDisp : class, IDisposable
        {
            TDisp disposable = null;
            try
            {
                foreach (var item in baseEnumerable)
                {
                    disposable?.Dispose();

                    disposable = disposableGetter(item);
                    yield return disposable;
                }
            }
            finally
            {
                disposable?.Dispose();
            }
        }









        public static IEnumerable<T> Do<T>(this IEnumerable<T> baseEnumerable,
            Action<T> action)
        {
            foreach (var item in baseEnumerable)
            {
                action(item);
                yield return item;
            }
        }




        public static IEnumerable<TOut> Attempt<TIn, TOut>(this IEnumerable<TIn> baseEnumerable,
            Func<TIn, TOut> action)
        {
            foreach (var item in baseEnumerable)
            {
                TOut output;
                try
                {
                    output = action(item);
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine("Attempt failed, skipping. Error: " + e);
                    continue;
                }
                yield return output;
            }
        }
    }
}