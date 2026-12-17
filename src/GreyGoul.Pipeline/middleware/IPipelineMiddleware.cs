namespace greyGhoul.pipeline.middleware;

/// <summary>Defines a cross-cutting handler that wraps each pipeline stage execution.</summary>
/// <typeparam name="TContext">The reference-type context flowing through the pipeline.</typeparam>
public interface IPipelineMiddleware<TContext> where TContext : class
{
    /// <summary>Executes the middleware logic around the next link in the chain.</summary>
    /// <param name="context">Per-stage execution state (index, total, metric slot).</param>
    /// <param name="next">Delegate to the next middleware or the core stage body.</param>
    /// <param name="cancellationToken">Token to abort the pipeline in-flight.</param>
    /// <example><![CDATA[await mw.Invoke(ctx, () => stage.ExecuteAsync(ctx, ct), ct);]]></example>
    Task Invoke(
    StageExecutionContext<TContext> context,
        Func<Task> next,
        CancellationToken cancellationToken);
}
