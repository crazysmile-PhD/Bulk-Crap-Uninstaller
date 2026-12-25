using UninstallTools.Junk.Confidence;

#nullable enable annotations
namespace UninstallTools.Junk.Containers
{
    public interface IJunkResult
    {



        ConfidenceCollection Confidence { get; }




        void Backup(string backupDirectory);




        IJunkSource? Source { get; }




        ApplicationUninstallerEntry? Application { get; }

        string GetDisplayName();




        void Open();




        string ToLongString();
    }
}