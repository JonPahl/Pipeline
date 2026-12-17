namespace greyGhoul.pipeline;

/// <summary>Orchestrates sequential execution of pipeline stages with configurable retry policies and middleware.</summary>
/// <typeparam name="T">The type of context flowing through each stage in the pipeline. Must be a reference type.</typeparam>
public interface IPipeline<T> where T : class
{
    /// <summary>Adds a new processing stage to the end of the queue. Throws if a duplicate display name exists.</summary>
    /// <param name="stage">The pipeline stage instance to register.</param>
    /// <param name="policy">Optional retry policy for this specific stage.</param>
    /// <returns>The runner instance for fluent chaining.</returns>
    /// <example><![CDATA[runner.AddStage(new ParseStage(), retryPolicy);]]></example>
    /// <exception cref="ArgumentException">Thrown when a stage with the same display name is already registered.</exception>
    IPipeline<T> AddStage(IPipelineStage<T> stage, IAsyncPolicy? policy = null);

    /// <summary>Removes a previously registered stage by its display name.</summary>
    /// <param name="name">The display name of the stage to remove.</param>
    /// <returns>The runner instance for fluent chaining.</returns>
    /// <example><![CDATA[runner.RemoveStage("Parsing files…");]]></example>
    /// <exception cref="KeyNotFoundException">Thrown when no registered stage matches <paramref name="name"/>.</exception>
    IPipeline<T> RemoveStage(string name);

    /// <summary>Repositions a stage within the pipeline execution order.</summary>
    /// <param name="fromName">The name of the stage to move.</param>
    /// <param name="newIndex">Zero-based target index, clamped to valid range.</param>
    /// <returns>The runner instance for fluent chaining.</returns>
    /// <example><![CDATA[runner.Reorder("Parsing files…", 0);]]></example>
    IPipeline<T> Reorder(string fromName, int newIndex);

    /// <summary>Configures retry attempts and backOff delay for a named stage.</summary>
    /// <param name="stageName">The name of the stage to configure.</param>
    /// <param name="maxAttempts">Maximum retry attempts after initial failure.</param>
    /// <param name="backOff">Function returning the delay for a given attempt index.</param>
    /// <returns>The runner instance for fluent chaining.</returns>
    /// <example>
    /// <![CDATA[runner.SetRetryPolicy("Embedding", 5, a => TimeSpan.FromSeconds(a * 2));]]>
    /// </example>
    /// <exception cref="KeyNotFoundException">Thrown when no registered stage matches <paramref name="stageName"/>.</exception>
    IPipeline<T> SetRetryPolicy(string stageName, int maxAttempts, Func<int, TimeSpan> backOff);

    /// <summary>Appends a middleware handler that wraps each stage's execution in the pipeline chain.</summary>
    /// <param name="middleware">Delegate receiving the stage context, next link, and a cancellation token.</param>
    /// <returns>The pipeline instance for fluent chaining.</returns>
    /// <example><![CDATA[runner.UseMiddleware(async (ctx, next, ct) => { await Log(ctx); await next(); });]]></example>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="middleware"/> is null.</exception>
    IPipeline<T> UseMiddleware(
        Func<StageExecutionContext<T>, Func<Task>, CancellationToken, Task> middleware);

    /// <summary>Executes all stages in order, applying retries and logging progress.</summary>
    /// <param name="context">Shared embedding context passed through each stage.</param>
    /// <param name="ct">Token to cancel the entire pipeline execution.</param>
    /// <returns>The enriched context after all stages complete.</returns>
    /// <example><![CDATA[EmbeddingContext result = await runner.ExecuteAsync(ctx, ct);]]></example>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is null.</exception>
    Task<T> ExecuteAsync(T context, CancellationToken ct);
}
