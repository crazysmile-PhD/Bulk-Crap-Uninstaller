using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Configuration;
using System.Linq.Expressions;
using System.Reflection;

#nullable enable annotations

namespace Klocman.Binding.Settings;

public partial class SettingBinder<TSettingClass> where TSettingClass : ApplicationSettingsBase
{
    private sealed class Subscription(string name, object tag, Action<Subscription, object> notify)
    {
        public string Name { get; } = name;
        public object Tag { get; } = tag ?? throw new ArgumentNullException(nameof(tag));
        public Action? Detach { get; set; }
        public volatile bool Active = true;

        public void Send(object value)
        {
            if (Active) notify(this, value);
        }
    }

    private readonly List<Subscription> _subscriptions = [];

    public SettingBinder(TSettingClass settingSet)
    {
        Settings = settingSet ?? throw new ArgumentNullException(nameof(settingSet));
        Settings.PropertyChanged += (_, e) => Dispatch(entry =>
            string.IsNullOrEmpty(e.PropertyName) || entry.Name == e.PropertyName);
    }

    public TSettingClass Settings { get; }

    private static PropertyInfo Property(LambdaExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return expression.Body is MemberExpression { Member: PropertyInfo property } ? property :
            throw new ArgumentException("Expected a property expression.", nameof(expression));
    }

    public void BindProperty<TProperty, TPropertyClass>(TPropertyClass targetClass,
        Expression<Func<TPropertyClass, TProperty>> targetProperty,
        string eventHandlerName, Expression<Func<TSettingClass, TProperty>> selectedSetting, object tag)
        where TPropertyClass : class
    {
        var propertyInfo = Property(targetProperty);
        var eventInfo = typeof(TPropertyClass).GetEvent(eventHandlerName,
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);

        if (eventInfo == null)
            throw new ArgumentException(@"Event name is invalid or the event is not public",
                nameof(eventHandlerName));

        Bind(x => propertyInfo.SetValue(targetClass, x),
            () => (TProperty)propertyInfo.GetValue(targetClass)!,
            handler => eventInfo.AddEventHandler(targetClass, handler),
            handler => eventInfo.RemoveEventHandler(targetClass, handler), selectedSetting, tag);
    }

    public void BindProperty<TProperty, TPropertyClass>(TPropertyClass targetClass,
        Expression<Func<TPropertyClass, TProperty>> targetProperty,
        Expression<Func<TSettingClass, TProperty>> selectedSetting, object tag)
        where TPropertyClass : class, INotifyPropertyChanged
    {
        var propertyInfo = Property(targetProperty);
        var propertyName = propertyInfo.Name;

        EventHandler? handlerCallback = null;

        void PropertyChangedHandler(object? sender, PropertyChangedEventArgs args)
        {
            if (string.IsNullOrEmpty(args.PropertyName) || propertyName == args.PropertyName)
                handlerCallback?.Invoke(sender, args);
        }

        Bind(x => propertyInfo.SetValue(targetClass, x),
            () => (TProperty)propertyInfo.GetValue(targetClass)!,
            handler =>
            {
                handlerCallback = handler;
                targetClass.PropertyChanged += PropertyChangedHandler;
            },
            _ => targetClass.PropertyChanged -= PropertyChangedHandler,
            selectedSetting,
            tag);
    }

    public void Bind<T>(Action<T> setter, Func<T> getter,
        Action<EventHandler> registerEvent, Action<EventHandler> unregisterEvent,
        Expression<Func<TSettingClass, T>> targetSetting, object tag)
    {
        ArgumentNullException.ThrowIfNull(registerEvent);
        ArgumentNullException.ThrowIfNull(unregisterEvent);
        var property = Property(targetSetting);

        ArgumentNullException.ThrowIfNull(setter);
        ArgumentNullException.ThrowIfNull(getter);
        var updating = false;
        var entry = new Subscription(property.Name, tag, UpdateControl);
        entry.Detach = () => unregisterEvent(UpdateSetting);
        registerEvent(UpdateSetting);
        lock (_subscriptions) _subscriptions.Add(entry);

        void UpdateSetting(object? sender, EventArgs args)
        {
            if (!entry.Active || updating) return;
            var value = getter();
            if (entry.Active) property.SetValue(Settings, value);
        }

        void UpdateControl(Subscription binding, object value)
        {
            var current = getter();
            if (!binding.Active || Equals(current, value)) return;
            var previous = updating;
            updating = true;
            try { setter((T)value); }
            finally { updating = previous; }
        }
    }

    public void Subscribe<TProperty, TPropertyClass>(TPropertyClass targetClass,
        Expression<Func<TPropertyClass, TProperty>> targetProperty,
        Expression<Func<TSettingClass, TProperty>> selectedSetting, object tag)
    {
        var property = Property(targetProperty);
        Subscribe((_, args) => property.SetValue(targetClass, args.NewValue), selectedSetting, tag);
    }

    public void Subscribe<TProperty>(EventHandler<SettingChangedEventArgs<TProperty>> handler,
        Expression<Func<TSettingClass, TProperty>> selectedSetting, object tag)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var entry = new Subscription(Property(selectedSetting).Name, tag,
            (sender, value) => handler(sender, new SettingChangedEventArgs<TProperty>((TProperty)value)));
        lock (_subscriptions) _subscriptions.Add(entry);
    }

    public void RemoveHandlers(object groupTag)
    {
        // Unhooking one control can raise events on the rest of the form.
        List<Subscription> removed;
        lock (_subscriptions)
        {
            removed = _subscriptions.FindAll(entry => Equals(entry.Tag, groupTag));
            foreach (var entry in removed) entry.Active = false;
            _subscriptions.RemoveAll(static entry => !entry.Active);
        }
        foreach (var entry in removed) entry.Detach?.Invoke();
    }

    public void SendUpdates() => Dispatch(static _ => true);

    public void SendUpdates(object groupTag) => Dispatch(entry => Equals(entry.Tag, groupTag));

    private void Dispatch(Predicate<Subscription> matches)
    {
        Subscription[] snapshot;
        lock (_subscriptions) snapshot = [.. _subscriptions];
        foreach (var entry in snapshot)
            if (entry.Active && matches(entry)) entry.Send(Settings[entry.Name]);
    }
}
