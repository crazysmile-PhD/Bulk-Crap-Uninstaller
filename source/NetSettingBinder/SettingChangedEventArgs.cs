using System;

namespace Klocman.Binding.Settings
{




    public class SettingChangedEventArgs<T> : EventArgs
    {
        internal SettingChangedEventArgs(T value)
        {
            if (value == null)
                throw new ArgumentNullException(nameof(value));
            NewValue = value;
        }




        public T NewValue { get; }
    }
}