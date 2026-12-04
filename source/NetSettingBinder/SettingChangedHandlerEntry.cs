using System;

namespace Klocman.Binding.Settings
{



    internal sealed class SettingChangedHandlerEntry<T> : ISettingChangedHandlerEntry
    {
        internal SettingChangedHandlerEntry(SettingChangedEventHandler<T> handler, object tag)
        {
            Handler = handler ?? throw new ArgumentNullException(nameof(handler));
            Tag = tag ?? throw new ArgumentNullException(nameof(tag));
        }

        private SettingChangedEventHandler<T> Handler { get; }
        public object Tag { get; set; }




        void ISettingChangedHandlerEntry.SendEvent(object value)
        {
            Handler(this, new SettingChangedEventArgs<T>((T) value));
        }
    }
}