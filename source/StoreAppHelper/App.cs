using Klocman;

namespace StoreAppHelper
{
#nullable enable annotations
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "Preserve the existing public API.")]
    public sealed class App : IHelperRecord
    {
        public App(string fullName, string displayName, string publisherDisplayName, string? logo,
            string installedLocation, bool isProtected)
        {
            FullName = fullName;
            DisplayName = displayName;
            PublisherDisplayName = publisherDisplayName;
            Logo = logo;
            InstalledLocation = installedLocation;
            IsProtected = isProtected;
        }

        public string FullName { get; }
        public string DisplayName { get; }
        public string PublisherDisplayName { get; }
        public string? Logo { get; }
        public string InstalledLocation { get; }
        public bool IsProtected { get; }

        static int IHelperRecord.FieldWidth => nameof(PublisherDisplayName).Length;

        void IHelperRecord.WriteFields(HelperRecordWriter writer)
        {
            writer.Field(nameof(FullName), FullName);
            writer.Field(nameof(DisplayName), DisplayName);
            writer.Field(nameof(PublisherDisplayName), PublisherDisplayName);
            writer.Field(nameof(Logo), Logo);
            writer.Field(nameof(InstalledLocation), InstalledLocation);
            writer.Field(nameof(IsProtected), IsProtected);
        }
    }
#nullable restore annotations
}
