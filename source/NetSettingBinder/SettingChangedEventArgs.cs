using System;

namespace Klocman.Binding.Settings
{

    public class SettingChangedEventArgs<T> : EventArgs
    {
        internal SettingChangedEventArgs(T value)
        {
            ArgumentNullException.ThrowIfNull(value);
            NewValue = value;
        }

        public T NewValue { get; }
    }
}