// --------------------------------------------------------------------------------------------------------------------
// <copyright file="StoragePath.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

using System;

namespace NBug.Core.Util.Storage
{




    public struct StoragePath
    {
        private static Enums.StoragePath storagePathEnum;
        private static string storagePathString;

        internal StoragePath(Enums.StoragePath storagePath)
        {
            storagePathEnum = storagePath;
        }

        internal StoragePath(string storagePath)
        {
            storagePathString = storagePath;
            storagePathEnum = Enums.StoragePath.Custom;
        }

        public static implicit operator StoragePath(Enums.StoragePath path)
        {
            return new StoragePath(path);
        }

        public static implicit operator StoragePath(string path)
        {
            foreach (Enums.StoragePath value in Enum.GetValues(typeof (Enums.StoragePath)))
            {
                if (value.ToString() == path)
                {
                    return new StoragePath(value);
                }
            }

            return new StoragePath(path);
        }

        public static implicit operator Enums.StoragePath(StoragePath path)
        {
            return storagePathEnum;
        }

        public static implicit operator string(StoragePath path)
        {
            return storagePathString;
        }
    }
}