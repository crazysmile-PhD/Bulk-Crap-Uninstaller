/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using Klocman.Binding.Settings;

namespace BulkCrapUninstaller.Properties
{
    internal sealed partial class Settings
    {
        private SettingBinder<Settings>? _settingManager;

        public SettingBinder<Settings> SettingBinder
            => _settingManager ??= new SettingBinder<Settings>(this);
    }
}