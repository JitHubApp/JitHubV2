using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.Tests.TestSupport.Gists;

/// <summary>A telemetry sink that fails only for "gists.action.executed" and records every other event.</summary>
internal sealed class ThrowingActionTelemetryService : ITelemetryService
{
    public RecordingTelemetryService Other { get; } = new();

    public void TrackEvent(string name, IReadOnlyDictionary<string, string?>? properties = null)
    {
        if (string.Equals(name, "gists.action.executed", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Injected telemetry sink failure.");
        }

        Other.TrackEvent(name, properties);
    }

    public void TrackMetric(string name, double value, IReadOnlyDictionary<string, string?>? properties = null)
    {
    }

    public IPerformanceTrace StartTrace(string name, IReadOnlyDictionary<string, string?>? properties = null) =>
        Other.StartTrace(name, properties);
}
