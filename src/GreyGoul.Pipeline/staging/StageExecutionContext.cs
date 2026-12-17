namespace greyGhoul.pipeline.staging;

/// <summary>Carries per-stage execution state (index, total, metric) through the middleware chain.</summary>
public sealed record StageExecutionContext<TContext>(
    IPipelineStage<TContext> Stage,
    TContext PipelineContext,
    int StageIndex,
    int StageTotal) where TContext : class
{
    /// <summary>Accumulated metrics populated by middleware (e.g. the timing middleware).</summary>
    /// <example><![CDATA[ctx.Metric = new StageMetric { StageName = "Parse", Success = true };]]></example>
    public StageMetric? Metric { get; set; }
}
