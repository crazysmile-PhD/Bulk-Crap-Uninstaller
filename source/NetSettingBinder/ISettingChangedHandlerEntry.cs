namespace Klocman.Binding.Settings
{
    internal interface ISettingChangedHandlerEntry
    {
        object Tag { get; set; }
        void Detach();
        void SendEvent(object value);
    }
}