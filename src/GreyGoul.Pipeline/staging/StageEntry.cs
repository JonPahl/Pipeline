namespace greyGhoul.pipeline.staging;

/// <summary>Holds a stage reference along with its retry configuration for pipeline execution.</summary>
/// <example><![CDATA[StageEntry e = new(stage);]]></example>
public sealed record StageEntry<T>(IPipelineStage<T> Stage, IAsyncPolicy? Policy)
{
    /// <summary>Gets the display name of the wrapped pipeline stage.</summary>
    /// <example><![CDATA[string n = entry.Name;]]></example>
    public string Name => Stage.Name;

    /// <summary>Maximum retry attempts after the initial failure.</summary>
    /// <example><![CDATA[entry.MaxAttempts = 5;]]></example>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>Function returning the delay for a given retry attempt index.</summary>
    /// <example><![CDATA[entry.Backoff = a => TimeSpan.FromSeconds(a * 2);]]></example>
    public Func<int, TimeSpan> Backoff { get; set; } =
        a => TimeSpan.FromSeconds(Math.Pow(2, a));

    /// <summary>Created once when the retry policy is (re)configured.</summary>
    /// <example><![CDATA[AsyncRetryPolicy? p = entry.CachedPolicy;]]></example>
    public IAsyncPolicy? CachedPolicy { get; set; } = Policy;
}
