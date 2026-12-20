using System;
using System.Threading;
using System.Threading.Tasks;

namespace RustPlusDesk.Services;

/// <summary>
/// Repair outcomes surfaced to the desktop's FCM health check.
/// </summary>
public static class FcmRepairService
{
    public enum RepairOutcome
    {
        Repaired,
        NeedsFullRePair,
        Failed
    }

    public sealed record RepairResult(RepairOutcome Outcome, string? Detail = null);

    /// <summary>
    /// The public registration API does not provide a silent refresh using an existing Rust+ token.
    /// Do not discard working credentials or open a login window from a background health check;
    /// ask the user to run the explicit Pairing flow instead.
    /// </summary>
    public static Task<RepairResult> TryRepairAsync(Action<string> log, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(log);
        ct.ThrowIfCancellationRequested();

        const string detail = "This registration flow requires an interactive Steam sign-in. Run Pairing to renew it.";
        log("[fcm-repair] Silent renewal is not available; a user-initiated re-pair is required.");
        return Task.FromResult(new RepairResult(RepairOutcome.NeedsFullRePair, detail));
    }
}
