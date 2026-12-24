/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using UninstallTools.Junk.Confidence;

#nullable enable annotations
namespace UninstallTools.Junk.Containers
{
    public interface IJunkResult
    {



        ConfidenceCollection Confidence { get; }




        void Backup(string backupDirectory);




        void Delete();




        IJunkSource? Source { get; }




        ApplicationUninstallerEntry? Application { get; }

        string GetDisplayName();




        void Open();




        string ToLongString();
    }
}