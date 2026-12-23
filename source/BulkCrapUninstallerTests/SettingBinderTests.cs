using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Configuration;
using Klocman.Binding.Settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    [SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "MSTest discovers public test classes.")]
    public class SettingBinderTests
    {
        [TestMethod]
        public void PropertyBindingSynchronizesSettingsAndTarget()
        {
            var settings = new TestSettings();
            var target = new TestTarget();
            var binder = new SettingBinder<TestSettings>(settings);
            binder.BindProperty(target, x => x.Text, x => x.Text, this);

            binder.SendUpdates();
            Assert.AreEqual("initial", target.Text);

            target.Text = "from target";
            Assert.AreEqual("from target", settings.Text);

            settings.Text = "from settings";
            Assert.AreEqual("from settings", target.Text);
        }

        [TestMethod]
        public void BindRejectsMissingEventCallbacksBeforeRegistering()
        {
            var binder = new SettingBinder<TestSettings>(new TestSettings());
            var registrations = 0;
            Assert.Throws<ArgumentNullException>(() => binder.Bind<string>(
                _ => { }, () => "value", _ => registrations++, null!, x => x.Text, this));
            Assert.AreEqual(0, registrations);
        }

        private sealed class TestSettings : ApplicationSettingsBase
        {
            [UserScopedSetting]
            [DefaultSettingValue("initial")]
            public string Text
            {
                get => (string)this[nameof(Text)];
                set => this[nameof(Text)] = value;
            }
        }

        private sealed class TestTarget : INotifyPropertyChanged
        {
            private string _text = string.Empty;
#nullable enable annotations
            public event PropertyChangedEventHandler? PropertyChanged;
#nullable restore annotations
            public string Text
            {
                get => _text;
                set
                {
                    if (_text == value) return;
                    _text = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
                }
            }
        }
    }
}
