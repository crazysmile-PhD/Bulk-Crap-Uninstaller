/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using Klocman.Binding.Settings;

namespace BulkCrapUninstaller.Properties
{





    internal sealed partial class Settings
    {
        private SettingBinder<Settings> _settingManager;

        public SettingBinder<Settings> SettingBinder
            => _settingManager ?? (_settingManager = new SettingBinder<Settings>(this));
    }
}