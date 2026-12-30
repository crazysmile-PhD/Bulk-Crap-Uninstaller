using System;
using System.ComponentModel;
using System.Configuration;
using Klocman.Binding.Settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class SettingBinderTests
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

        [TestMethod]
        [TestCategory("P2Regression")]
        [TestCategory("BCU-30")]
        [DataRow(false)]
        [DataRow(true)]
        public void AFailedSetterRestoresWritebackExactlyOnceUnlessRemoved(bool remove)
        {
            var settings = new TestSettings();
            var binder = new SettingBinder<TestSettings>(settings);
            EventHandler? changed = null;
            var text = string.Empty;
            var setterCalls = 0;
            var writes = 0;
            settings.PropertyChanged += (_, _) => writes++;
            binder.Bind<string>(value =>
            {
                if (++setterCalls == 1)
                {
                    if (remove) binder.RemoveHandlers(this);
                    throw new InvalidOperationException();
                }
                text = value;
                changed?.Invoke(this, EventArgs.Empty);
            }, () => text, h => changed += h, h => changed -= h, x => x.Text, this);
            Assert.ThrowsExactly<InvalidOperationException>(() => binder.SendUpdates(this));
            text = "edit";
            changed?.Invoke(this, EventArgs.Empty);
            Assert.AreEqual(remove ? "initial" : text, settings.Text);
            Assert.AreEqual(remove ? 0 : 1, writes);
            settings.Text = "updated";
            Assert.AreEqual(remove ? "edit" : "updated", text);
            Assert.AreEqual(remove ? 1 : 2, writes);
            Assert.AreEqual(remove ? 0 : 1, changed?.GetInvocationList().Length ?? 0);
            binder.RemoveHandlers(this);
            Assert.IsNull(changed);
        }

        [TestMethod]
        [TestCategory("P2Regression")]
        [TestCategory("BCU-30")]
        public void RemovingATagDuringSuccessfulWritebackDoesNotResubscribe()
        {
            var settings = new TestSettings();
            var binder = new SettingBinder<TestSettings>(settings);
            EventHandler? changed = null;
            var text = string.Empty;
            binder.Bind<string>(value =>
            {
                text = value;
                binder.RemoveHandlers(this);
            }, () => text, h => changed += h, h => changed -= h, x => x.Text, this);
            binder.SendUpdates(this);
            Assert.AreEqual("initial", text);
            Assert.IsNull(changed);
            settings.Text = "after";
            Assert.AreEqual("initial", text);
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
