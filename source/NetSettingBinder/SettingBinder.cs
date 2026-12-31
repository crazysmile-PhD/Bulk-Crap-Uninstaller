using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Configuration;
using System.Linq.Expressions;
using System.Reflection;

#nullable enable annotations

namespace Klocman.Binding.Settings
{

    public partial class SettingBinder<TSettingClass> where TSettingClass : ApplicationSettingsBase
    {
        private readonly LockedList<KeyValuePair<string, ISettingChangedHandlerEntry>> _eventEntries;

        public SettingBinder(TSettingClass settingSet)
        {
            _eventEntries = new LockedList<KeyValuePair<string, ISettingChangedHandlerEntry>>();
            Settings = settingSet ?? throw new ArgumentNullException(nameof(settingSet));
            Settings.PropertyChanged += PropertyChangedCallback;
        }

        public TSettingClass Settings { get; }

        public void BindProperty<TProperty, TPropertyClass>(TPropertyClass targetClass,
            Expression<Func<TPropertyClass, TProperty>> targetProperty,
            string eventHandlerName, Expression<Func<TSettingClass, TProperty>> selectedSetting, object tag)
            where TPropertyClass : class
        {
            var propertyInfo = ReflectionTools.GetPropertyInfo(targetProperty);
            var eventInfo = typeof(TPropertyClass).GetEvent(eventHandlerName,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);

            if (eventInfo == null)
                throw new ArgumentException(@"Event name is invalid or the event is not public",
                    nameof(eventHandlerName));

            Bind(x => propertyInfo.SetValue(targetClass, x, null),
                () => (TProperty)propertyInfo.GetValue(targetClass, null)!,
                handler => eventInfo.AddEventHandler(targetClass, handler),
                handler => eventInfo.RemoveEventHandler(targetClass, handler), selectedSetting, tag);
        }

        public void BindProperty<TProperty, TPropertyClass>(TPropertyClass targetClass,
            Expression<Func<TPropertyClass, TProperty>> targetProperty,
            Expression<Func<TSettingClass, TProperty>> selectedSetting, object tag)
            where TPropertyClass : class, INotifyPropertyChanged
        {
            var propertyInfo = ReflectionTools.GetPropertyInfo(targetProperty);
            var propertyName = propertyInfo.Name;
            var eventInterface = (INotifyPropertyChanged)targetClass;

            EventHandler? handlerCallback = null;

            void PropertyChangedHandler(object? sender, PropertyChangedEventArgs args)
            {
                if (propertyName.Equals(args.PropertyName, StringComparison.Ordinal))
                    handlerCallback?.Invoke(sender, args);
            }

            Bind(x => propertyInfo.SetValue(targetClass, x, null),
                () => (TProperty)propertyInfo.GetValue(targetClass, null)!,
                handler =>
                {
                    handlerCallback = handler;
                    eventInterface.PropertyChanged += PropertyChangedHandler;
                },
                handler =>
                {
                    eventInterface.PropertyChanged -= PropertyChangedHandler;
                },
                selectedSetting,
                tag);
        }

        public void Bind<T>(Action<T> setter, Func<T> getter,
            Action<EventHandler> registerEvent, Action<EventHandler> unregisterEvent,
            Expression<Func<TSettingClass, T>> targetSetting, object tag)
        {
            ArgumentNullException.ThrowIfNull(registerEvent);
            ArgumentNullException.ThrowIfNull(unregisterEvent);
            var property = ReflectionTools.GetPropertyInfo(targetSetting);

            var updating = false;
            var attached = true;

            void CheckedChanged(object? x, EventArgs y)
            {
                if (!attached || updating) return;
                var value = getter();
                if (attached) property.SetValue(Settings, value, null);
            }

            void SettingChanged(object? x, SettingChangedEventArgs<T> y)
            {
                var remoteValue = getter();
                if (!attached) return;
                if ((remoteValue != null && !remoteValue.Equals(y.NewValue)) || (remoteValue == null && y.NewValue != null))
                {
                    var previous = updating;
                    updating = true;
                    try { setter(y.NewValue); }
                    finally { updating = previous; }
                }
            }

            var entry = new SettingChangedHandlerEntry<T>(SettingChanged, tag, () =>
            {
                // An event already being dispatched may still contain this delegate.
                attached = false;
                unregisterEvent(CheckedChanged);
            });
            registerEvent(CheckedChanged);
            _eventEntries.Add(new KeyValuePair<string, ISettingChangedHandlerEntry>(property.Name, entry));
        }

        public void Subscribe<TProperty, TPropertyClass>(TPropertyClass targetClass,
            Expression<Func<TPropertyClass, TProperty>> targetProperty,
            Expression<Func<TSettingClass, TProperty>> selectedSetting, object tag)
        {
            var property = ReflectionTools.GetPropertyInfo(targetProperty);

            Subscribe((sender, args) => property.SetValue(targetClass, args.NewValue, null), selectedSetting, tag);
        }

        public void Subscribe<TProperty>(EventHandler<SettingChangedEventArgs<TProperty>> handler,
            Expression<Func<TSettingClass, TProperty>> selectedSetting, object tag)
        {
            var name = ReflectionTools.GetPropertyName(selectedSetting);
            _eventEntries.Add(new KeyValuePair<string, ISettingChangedHandlerEntry>(name,
                new SettingChangedHandlerEntry<TProperty>(handler, tag)));
        }

        public void RemoveHandlers(object groupTag)
        {
            // Detach after removal. Control event accessors can re-enter this binder.
            foreach (var pair in _eventEntries)
                if (Equals(pair.Value.Tag, groupTag) && _eventEntries.Remove(pair))
                    pair.Value.Detach();
        }

        public void SendUpdates()
        {
            foreach (var entry in _eventEntries)
            {
                entry.Value.SendEvent(Settings[entry.Key]);
            }
        }

        public void SendUpdates(object groupTag)
        {
            foreach (var entry in _eventEntries)
            {
                if (Equals(entry.Value.Tag, groupTag))
                {
                    entry.Value.SendEvent(Settings[entry.Key]);
                }
            }
        }

        private void PropertyChangedCallback(object? sender, PropertyChangedEventArgs e)
        {
            foreach (var entry in _eventEntries)
            {
                if (entry.Key.Equals(e.PropertyName, StringComparison.Ordinal))
                {
                    entry.Value.SendEvent(Settings[e.PropertyName]);
                }
            }
        }
    }
}