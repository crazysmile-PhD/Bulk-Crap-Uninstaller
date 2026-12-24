/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
namespace UninstallTools
{
    public sealed class ListGenerationProgress
    {
        internal ListGenerationProgress(int currentCount, int totalCount, string message)
        {
            TotalCount = totalCount;
            Message = message;
            CurrentCount = currentCount;
        }

        public int CurrentCount { get; internal set; }

        public int TotalCount { get; internal set; }

        public string Message { get; internal set; }

        public ListGenerationProgress? Inner { get; internal set; }

        public delegate void ListGenerationCallback(ListGenerationProgress progressReport);
    }
}
