using System;

namespace Klocman.Binding.Settings
{

    internal sealed class SettingChangedHandlerEntry<T> : ISettingChangedHandlerEntry
    {
        internal SettingChangedHandlerEntry(EventHandler<SettingChangedEventArgs<T>> handler, object tag, Action? detach = null)
        {
            Handler = handler ?? throw new ArgumentNullException(nameof(handler));
            Tag = tag ?? throw new ArgumentNullException(nameof(tag));
            _detach = detach;
        }

        private readonly Action? _detach;
        private bool _detached;

        public void Detach()
        {
            if (_detached) return;
            _detached = true;
            _detach?.Invoke();
        }

        private EventHandler<SettingChangedEventArgs<T>> Handler { get; }
        public object Tag { get; set; }

        void ISettingChangedHandlerEntry.SendEvent(object value)
        {
            if (!_detached) Handler(this, new SettingChangedEventArgs<T>((T) value));
        }
    }
}