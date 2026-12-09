/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace UninstallTools
{
    internal static class ThreadedWorkSpreader
    {
        private const int MaxWorkersPerBucket = 2;

        internal static TState[] Run<TData, TState>(IList<IList<TData>> dataBuckets, Func<int, TState> createState,
            Func<TData, string> getName, Action<TData, TState> processItem, ListGenerationProgress.ListGenerationCallback reportProgress)
        {
            ArgumentNullException.ThrowIfNull(dataBuckets);
            ArgumentNullException.ThrowIfNull(createState);
            ArgumentNullException.ThrowIfNull(getName);
            ArgumentNullException.ThrowIfNull(processItem);
            ArgumentNullException.ThrowIfNull(reportProgress);

            var partitions = new List<(IList<TData> Items, int Start, int End, TState State)>();
            var totalCount = 0;
            foreach (var bucket in dataBuckets)
            {
                var count = bucket.Count;
                if (count == 0) continue;
                totalCount = checked(totalCount + count);

                // Directory results are merged per worker, so the partition boundaries are significant.
                var workerCount = Math.Min(MaxWorkersPerBucket, count / 10 + 1);
                var partitionSize = count / workerCount + 1;
                for (var worker = 0; worker < workerCount; worker++)
                {
                    var start = worker * partitionSize;
                    var length = Math.Min(partitionSize, count - start);
                    partitions.Add((bucket, start, start + length, createState(length)));
                }
            }

            var progressLock = new Lock();
            var nextProgress = 0;
            ExceptionDispatchInfo? failure = null;

            var tasks = partitions.Select(partition => Task.Run(() =>
            {
                try
                {
                    for (var i = partition.Start; i < partition.End; i++)
                    {
                        var item = partition.Items[i];
                        if (!ReportItem(item)) break;
                        processItem(item, partition.State);
                    }
                }
                catch (Exception ex)
                {
                    RecordFailure(ex);
                }
                return partition.State;
            }));

            var states = Task.WhenAll(tasks).GetAwaiter().GetResult();
            failure?.Throw();
            return states;

            bool ReportItem(TData item)
            {
                lock (progressLock)
                {
                    if (Volatile.Read(ref failure) != null) return false;
                    try
                    {
                        var name = getName(item) ?? item?.ToString() ?? string.Empty;
                        reportProgress(new ListGenerationProgress(nextProgress++, totalCount, name));
                    }
                    catch (Exception ex)
                    {
                        // Publish a rejected item before another worker enters the callback.
                        RecordFailure(ex);
                        return false;
                    }
                    return Volatile.Read(ref failure) == null;
                }
            }

            void RecordFailure(Exception ex) =>
                Interlocked.CompareExchange(ref failure, ExceptionDispatchInfo.Capture(ex), null);
        }
    }
}
