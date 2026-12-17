namespace greyGhoul.pipeline;

/// <summary>Orchestrates sequential execution of pipeline stages with retry and progress tracking.</summary>
/// <param name="logger"></param>
/// <remarks>Thread-safe stage registration; supports reorder, remove, and per-stage retry policies.</remarks>
/// <typeparam name="TContext">The reference-type context object threaded through every pipeline stage.</typeparam>
/// <example><![CDATA[await runner.AddStage(s).ExecuteAsync(ctx, ct);]]></example>
public sealed class PipelineRunner<TContext>(ILogger logger)
    : IPipeline<TContext>, IPipelineIntrospection<TContext> where TContext : class
{
    private readonly List<Func<StageExecutionContext<TContext>, Func<Task>, CancellationToken, Task>> _middleware = [];

    private readonly Lock _gate = new();

    private readonly LinkedList<StageEntry<TContext>> _stages = new();

    /// <summary>Gets a point-in-time read-only list of stage names in execution order.</summary>
    /// <example><![CDATA[foreach (var n in runner.StageNames) Console.WriteLine(n);]]></example>
    public IReadOnlyList<string> StageNames => [.. _stages.Select(s => s.Stage.Name)];

    /// <summary>Registers a stage at the end of the queue; rejects duplicate names.</summary>
    /// <param name="stage">The pipeline stage instance to add.</param>
    /// <param name="policy">Optional Polly async retry policy for this stage.</param>
    /// <returns>The pipeline instance for fluent chaining.</returns>
    /// <example><![CDATA[runner.AddStage(new EmbedStage(), Policy.WrapAsync(retry));]]></example>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="stage"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when a stage with the same display name already exists.</exception>
    public IPipeline<TContext> AddStage(
        IPipelineStage<TContext> stage,
        IAsyncPolicy? policy = null)
    {
        ArgumentNullException.ThrowIfNull(stage);
        lock (_gate)
        {
            if (_stages.Any(s => s.Stage.Name == stage.Name))
            {
                throw new ArgumentException(
                    $"Stage '{stage.Name}' is already registered.", nameof(stage));
            }
            _stages.AddLast(new StageEntry<TContext>(stage, policy));
        }

        return this;
    }

    /// <summary>Removes all registered stages; intended for unit-test teardown.</summary>
    /// <example><![CDATA[runner.ClearStages();]]></example>
    public void ClearStages()
    {
        lock (_gate) _stages.Clear();
    }

    /// <summary>Runs every registered stage in order, applying retries and middleware.</summary>
    /// <param name="context">Shared context object passed through each stage.</param>
    /// <param name="ct">Token to cancel the entire pipeline execution.</param>
    /// <returns>The context enriched by all completed stages.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is null.</exception>
    public async Task<TContext> ExecuteAsync(TContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(context);

        var totalSw = Stopwatch.StartNew();

        List<StageEntry<TContext>> snapshot;
        lock (_gate)
            snapshot = [.. _stages];

        for (var i = 0; i < snapshot.Count; i++)
        {
            var entry = snapshot[i];
            var stage = entry.Stage;

            if (!stage.ShouldRun(context))
            {
                logger.LogInformation("Skipping stage [{Index}]: {Name}", i + 1, stage.Name);
                continue;
            }

            logger.LogInformation("Starting stage [{Index}/{Total}]: {Name}", i + 1, snapshot.Count, stage.Name);

            var execCtx = new StageExecutionContext<TContext>(stage, context, i, snapshot.Count);

            // Build the core pipeline (retry policy is optional wrapping).
            Func<Task> core = async () =>
            {
                if (entry.CachedPolicy is { } policy)
                {
                    await policy.ExecuteAsync(
                        async () => await stage.ExecuteAsync(context, ct).ConfigureAwait(false)
                    ).ConfigureAwait(false);
                }
                else
                {
                    await stage.ExecuteAsync(context, ct).ConfigureAwait(false);
                }
            };

            await executeStageWithMiddlewareAsync(execCtx, core, ct).ConfigureAwait(false);
        }

        totalSw.Stop();
        logger.LogInformation("Pipeline finished in {Total}", totalSw.Elapsed);
        return context;
    }

    /// <summary>UnRegisters a stage by its display name.</summary>
    /// <param name="name">The display name of the stage to remove.</param>
    /// <returns>The pipeline instance for fluent chaining.</returns>
    /// <example><![CDATA[runner.RemoveStage("Embedding vectors…");]]></example>
    /// <exception cref="KeyNotFoundException">Thrown when no registered stage matches <paramref name="name"/>.</exception>
    public IPipeline<TContext> RemoveStage(string name)
    {
        lock (_gate)
        {
            var node = _stages.FirstOrDefault(s => s.Stage.Name == name) ?? throw new KeyNotFoundException(name);
            _stages.Remove(node);
        }
        return this;
    }

    /// <summary>Moves a named stage to a new zero-based position in the execution order.</summary>
    /// <param name="fromName">The display name of the stage to reposition.</param>
    /// <param name="newIndex">Target zero-based index, clamped to valid range.</param>
    /// <returns>The pipeline instance for fluent chaining.</returns>
    /// <example><![CDATA[runner.Reorder("Embedding vectors…", 0);]]></example>
    /// <exception cref="KeyNotFoundException">Thrown when no registered stage matches <paramref name="fromName"/>.</exception>
    public IPipeline<TContext> Reorder(string fromName, int newIndex)
    {
        lock (_gate)
        {
            var entry = _stages.FirstOrDefault(s => s.Stage.Name == fromName)
                        ?? throw new KeyNotFoundException($"Stage '{fromName}' is not registered.");
            _stages.MoveTo(entry, Math.Clamp(newIndex, 0, _stages.Count - 1));
        }

        return this;
    }

    /// <summary>Configures retry count and exponential backoff for a named stage.</summary>
    /// <param name="stageName">The display name of the stage to configure.</param>
    /// <param name="maxAttempts">Maximum retry attempts after the initial failure.</param>
    /// <param name="backOff">Function mapping attempt index to a delay <see cref="TimeSpan"/>.</param>
    /// <returns>The pipeline instance for fluent chaining.</returns>
    /// <example><![CDATA[runner.SetRetryPolicy("Embedding", 3, a => TimeSpan.FromSeconds(Math.Pow(2, a)));]]></example>
    /// <exception cref="KeyNotFoundException">Thrown when no registered stage matches <paramref name="stageName"/>.</exception>
    public IPipeline<TContext> SetRetryPolicy(string stageName, int maxAttempts, Func<int, TimeSpan> backOff)
    {
        lock (_gate)
        {
            var entry = _stages.FirstOrDefault(s => s.Stage.Name == stageName)
                ?? throw new KeyNotFoundException(stageName);

            entry.MaxAttempts = maxAttempts;
            entry.Backoff = backOff;
            entry.CachedPolicy = Policy
                .Handle<HttpRequestException>()
                .Or<TimeoutException>()
                .WaitAndRetryAsync(maxAttempts, backOff);
        }

        return this;
    }

    /// <summary>Appends a middleware delegate to the per-stage execution chain.</summary>
    /// <param name="middleware">A delegate receiving context, next link, and cancellation token.</param>
    /// <returns>The pipeline instance for fluent chaining.</returns>
    /// <example><![CDATA[runner.UseMiddleware(async (ctx, next, ct) => { await Time(next, ct); });]]></example>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="middleware"/> is null.</exception>
    public IPipeline<TContext> UseMiddleware(Func<StageExecutionContext<TContext>, Func<Task>, CancellationToken, Task> middleware)
    {
        ArgumentNullException.ThrowIfNull(middleware);
        lock (_gate) _middleware.Add(middleware);
        return this;
    }

    /// <summary>Builds the middleware chain in reverse and invokes it for a single stage.</summary>
    /// <param name="ctx">The stage execution context to pass through each link.</param>
    /// <param name="pipeline">The core stage delegate (with optional retry wrapper).</param>
    /// <param name="ct">Token to abort the stage in-flight.</param>
    /// <example><![CDATA[await runner.executeStageWithMiddlewareAsync(ctx, core, ct);]]></example>
    private async Task executeStageWithMiddlewareAsync(
        StageExecutionContext<TContext> ctx, Func<Task> pipeline, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        List<Func<StageExecutionContext<TContext>, Func<Task>, CancellationToken, Task>> mws;
        lock (_gate) mws = [.. _middleware];

        for (var i = mws.Count - 1; i >= 0; i--)
        {
            var mw = mws[i];
            var nextRef = pipeline;
            pipeline = () => mw(ctx, nextRef, ct);
        }

        await pipeline().ConfigureAwait(false);
    }
}
