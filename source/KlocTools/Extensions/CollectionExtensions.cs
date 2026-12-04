/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Linq;

namespace Klocman.Extensions
{
    public static class CollectionExtensions
    {
        private static readonly Random R = new();
        



        public static IEnumerable<T> ToEnumerable<T>(this T obj)
        {
            return Enumerable.Repeat(obj, 1);
        }




        public static IEnumerable<T> SelectManyResursively<T>(this IEnumerable<T> enumerable, Func<T, IEnumerable<T>> subitemSelector)
        {
            return enumerable.SelectMany(
                x => Enumerable.Repeat(x, 1)
                .Concat(subitemSelector(x).SelectManyResursively(subitemSelector)));
        }




        public static void Move<T>(this IList<T> list, int oldIndex, int newIndex)
        {
            var item = list[oldIndex];
            list.RemoveAt(oldIndex);
            list.Insert(newIndex, item);
        }




        public static void MoveUp<T>(this IList<T> list, int oldIndex)
        {
            if (list.Count - 1 > oldIndex)
                list.Move(oldIndex, oldIndex + 1);
        }




        public static void MoveDown<T>(this IList<T> list, int oldIndex)
        {
            if (oldIndex > 0)
                list.Move(oldIndex, oldIndex - 1);
        }





        public static IDictionary<TKey, TValue> AsReadOnly<TKey, TValue>(this IDictionary<TKey, TValue> obj)
        {
            return new ReadOnlyDictionaryWrapper<TKey, TValue>(obj);
        }







        public static bool CountEquals<T>(this IEnumerable<T> collection, int count)
        {
            if (collection is ICollection<T> col)
                return col.Count == count;

            using (var enumerator = collection.GetEnumerator())
            {
                var i = 0;
                while (enumerator.MoveNext())
                {
                    i++;
                    if (i > count)
                        return false;
                }
                return i == count;
            }
        }




        public static IEnumerable<TSource> Distinct<TSource>(this IEnumerable<TSource> source,
            Func<TSource, TSource, bool> equalityComparator)
        {
            var seenItems = new List<TSource>();
            foreach (var item in source)
            {
                if (seenItems.Any(x => equalityComparator(item, x))) continue;

                seenItems.Add(item);
                yield return item;
            }
        }









        public static IEnumerable<T> DoForEach<T>(this IEnumerable<T> collection, Action<T> action)
        {
            foreach (var item in collection)
            {
                action(item);
                yield return item;
            }
        }







        public static void ForEach<T>(this IEnumerable<T> collection, Action<T> action)
        {
            foreach (var item in collection)
                action(item);
        }




        public static int GetPositionOfElement<T>(this T[] array, T element)
        {
            for (var i = 0; i < array.Length; i++)
            {
                if (EqualityComparer<T>.Default.Equals(array[i], element))
                    return i;
            }
            return -1;
        }




        public static T GetRandomElement<T>(this IEnumerable<T> items)
        {
            var list = items.ToList();
            switch (list.Count)
            {
                case 0:
                    return default(T);
                case 1:
                    return list[0];
                default:
                    return list[R.Next(0, list.Count)];
            }
        }






        public static void RemoveAll<T>(this IList<T> collection, IEnumerable<T> items)
        {
            foreach (var item in items)
            {
                if (collection.Contains(item))
                    collection.Remove(item);
            }
        }






        public static void RemoveAll<T>(this IList<T> collection, Func<T, bool> predicate)
        {
            foreach (var item in collection.Where(predicate).ToArray())
                collection.Remove(item);
        }







        public static T[] SubArray<T>(this T[] data, int index, int length)
        {
            var result = new T[length];
            Array.Copy(data, index, result, 0, length);
            return result;
        }




        public static bool Contains(this IEnumerable<string> data, string value, StringComparison options)
        {
            return data.Any(x => x.Equals(value, options));
        }
        




        public static IEnumerable<T> Rotate<T>(this ICollection<T> targets, int startIndex)
        {
            return targets.Skip(startIndex).Concat(targets.Take(startIndex));
        }
    }
}