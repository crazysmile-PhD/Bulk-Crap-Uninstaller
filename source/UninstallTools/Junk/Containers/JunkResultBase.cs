/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;
using Klocman.Tools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Properties;

#nullable enable annotations
namespace UninstallTools.Junk.Containers
{
    public abstract class JunkResultBase : IJunkResult
    {
        protected JunkResultBase(ApplicationUninstallerEntry? application, IJunkSource? source) : this(application, source, new ConfidenceCollection())
        {
        }

        protected JunkResultBase(ApplicationUninstallerEntry? application, IJunkSource? source, ConfidenceCollection confidence)
        {
            Application = application;
            Source = source;
            Confidence = confidence;
        }

        public ConfidenceCollection Confidence { get; }
        public IJunkSource? Source { get; }
        public ApplicationUninstallerEntry? Application { get; private set; }

        // Merging a package into a registry entry must carry its cleanup action with it.
        // Keep the original result intact for any other consumer of the source inventory.
        internal JunkResultBase ForApplication(ApplicationUninstallerEntry application)
        {
            var result = (JunkResultBase)MemberwiseClone();
            result.Application = application;
            return result;
        }

        public abstract void Backup(string backupDirectory);
        internal abstract void Delete();
        public abstract void Open();

        public abstract string GetDisplayName();
        public virtual string ToLongString()
        {
            return
                $@"{Application} - {Localisation.JunkRemover_Confidence}: {Confidence.GetConfidence()} - {
                    GetDisplayName()}";
        }




        protected string CreateBackupDirectory(string parent)
        {
            if (Application == null) throw new InvalidOperationException("A backup requires a target application.");
            var p = Path.Combine(parent, PathTools.SanitizeFileName(Application.DisplayName));
            Directory.CreateDirectory(p);
            return p;
        }

        public override string ToString()
        {
            return GetType().Name + " - " + GetDisplayName();
        }
    }
}