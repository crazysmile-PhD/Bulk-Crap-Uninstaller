namespace UninstallTools.Junk.Confidence;

public sealed record ConfidenceRecord(int Change, string Reason = "")
{
    internal bool ConfirmsOwnership { get; init; }
    internal bool Ambiguous { get; init; }
}
