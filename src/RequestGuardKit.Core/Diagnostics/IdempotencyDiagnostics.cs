using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace RequestGuardKit.Core;

/// <summary>
/// Built-in OpenTelemetry-compatible <see cref="ActivitySource"/> and <see cref="Meter"/>
/// for RequestGuardKit.
/// </summary>
public static class IdempotencyDiagnostics
{
    /// <summary>Name of the <see cref="ActivitySource"/> used for distributed tracing.</summary>
    public const string ActivitySourceName = "RequestGuardKit";

    /// <summary>Name of the <see cref="Meter"/> used for metrics.</summary>
    public const string MeterName = "RequestGuardKit";

    /// <summary>Activity source for idempotency execution spans.</summary>
    public static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    /// <summary>Meter for idempotency counters.</summary>
    public static readonly Meter Meter = new(MeterName);

    /// <summary>Number of requests served from the idempotency cache (replays).</summary>
    public static readonly Counter<long> Hits = Meter.CreateCounter<long>(
        "idempotency.hits",
        unit: "{request}",
        description: "Number of requests served from the idempotency cache.");

    /// <summary>Number of new requests that acquired an idempotency lock.</summary>
    public static readonly Counter<long> Misses = Meter.CreateCounter<long>(
        "idempotency.misses",
        unit: "{request}",
        description: "Number of new requests that acquired an idempotency lock.");

    /// <summary>Number of concurrent duplicate requests that hit an in-flight lock.</summary>
    public static readonly Counter<long> Conflicts = Meter.CreateCounter<long>(
        "idempotency.conflicts",
        unit: "{request}",
        description: "Number of concurrent duplicate requests that encountered an in-flight lock.");

    /// <summary>Number of requests rejected because the key was reused with a different payload.</summary>
    public static readonly Counter<long> FingerprintMismatches = Meter.CreateCounter<long>(
        "idempotency.fingerprint_mismatches",
        unit: "{request}",
        description: "Number of requests rejected due to idempotency key fingerprint mismatch.");

    /// <summary>Number of unexpected errors thrown by the idempotency store.</summary>
    public static readonly Counter<long> StoreErrors = Meter.CreateCounter<long>(
        "idempotency.store.errors",
        unit: "{error}",
        description: "Number of unexpected errors thrown by the idempotency store.");
}
