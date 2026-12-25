/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

namespace UninstallTools.Junk.Confidence;

public sealed record ConfidenceRecord(int Change, string Reason = "")
{
    // The policy must not depend on the translated explanation or on point totals.
    internal bool ConfirmsOwnership { get; init; }
    internal bool Ambiguous { get; init; }
}
