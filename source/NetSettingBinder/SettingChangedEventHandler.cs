using System.Diagnostics.CodeAnalysis;

namespace Klocman.Binding.Settings
{
    [SuppressMessage("Design", "CA1003:Use generic event handler instances", Justification = "Preserve the existing public delegate API for consumers.")]
    [SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Preserve the existing public delegate API for consumers.")]
    public delegate void SettingChangedEventHandler<TProperty>(
        object sender, SettingChangedEventArgs<TProperty> args);
}