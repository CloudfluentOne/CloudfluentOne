namespace CloudflareOne_Fluent.Services;

internal sealed record TunnelHealth(int LatencyTone, int LossTone, int Tone, string Description)
{
    internal static TunnelHealth From(double? latencyMs, double? lossPercent)
    {
        var latency = latencyMs is null ? 0 : latencyMs >= 200 ? 3 : latencyMs >= 100 ? 2 : 1;
        var loss = lossPercent is null ? 0 : lossPercent >= 5 ? 3 : lossPercent >= 1 ? 2 : 1;
        var tone = Math.Max(latency, loss);
        if (tone <= 1 && (latency == 0 || loss == 0)) tone = 0;
        return new(latency, loss, tone, tone switch
        {
            1 => "Good connection",
            2 => "Degraded connection",
            3 => "Poor connection",
            _ => "Limited tunnel data"
        });
    }
}
