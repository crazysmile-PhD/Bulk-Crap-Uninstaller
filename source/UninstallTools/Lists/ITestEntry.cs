namespace UninstallTools.Lists
{
    public interface ITestEntry
    {




        bool? TestEntry(ApplicationUninstallerEntry input);

        bool Enabled { get; set; }
    }
}