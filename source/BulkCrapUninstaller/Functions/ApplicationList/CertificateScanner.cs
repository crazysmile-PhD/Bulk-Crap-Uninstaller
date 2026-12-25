#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using UninstallTools;

namespace BulkCrapUninstaller.Functions.ApplicationList;

internal sealed class CertificateScanner(
    object fileGate,
    Action<Action> post,
    Action<IReadOnlyList<ApplicationUninstallerEntry>, int> report,
    Action<ApplicationUninstallerEntry>? inspect = null) : IDisposable
{
    private readonly InventoryReader<ApplicationUninstallerEntry> _reader = new("BCU certificate scan", post);

    internal void Scan(IEnumerable<ApplicationUninstallerEntry> rows) =>
        _reader.Scan(rows.Where(static item => !item.CertificateChecked), token => item =>
        {
            lock (fileGate)
            {
                token.ThrowIfCancellationRequested();
                if (!item.CertificateChecked)
                {
                    if (inspect == null) item.GetCertificate();
                    else inspect(item);
                }
            }
            return item;
        }, report);

    internal void Stop() => _reader.Stop();
    public void Dispose() => _reader.Dispose();
}
