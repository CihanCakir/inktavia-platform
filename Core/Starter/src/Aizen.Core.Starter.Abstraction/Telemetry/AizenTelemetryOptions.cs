namespace Aizen.Core.Starter.Abstraction.Telemetry;

public class AizenTelemetryOptions
{
    public int MetricsPort { get; set; } = 9464;
    public double TraceSampleRatio { get; set; } = 1.0;
}
