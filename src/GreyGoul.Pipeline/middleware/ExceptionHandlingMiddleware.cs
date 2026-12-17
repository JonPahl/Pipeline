namespace greyGhoul.pipeline.middleware;

/// <summary>Catches stage failures, records metrics, and wraps errors in <see cref="PipelineStageException"/>.</summary>
public sealed class ExceptionHandlingMiddleware<TContext>(ILogger logger, IOutputWriter writer)
    : IPipelineMiddleware<TContext>
    where TContext : class
{
    /// <summary>Wraps the next delegate, capturing timing and converting errors to a typed exception.</summary>
    /// <param name="context">Stage execution context carrying index, total, and metric slot.</param>
    /// <param name="next">The next middleware link or core stage delegate to invoke.</param>
    /// <param name="cancellationToken">Token to detect caller-initiated cancellation.</param>
    /// <example><![CDATA[await mw.Invoke(ctx, () => Task.CompletedTask, ct);]]></example>
    public async Task Invoke(
        StageExecutionContext<TContext> context,
        Func<Task> next,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var sw = Stopwatch.StartNew();

        try
        {
            await next().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Clean cancellation — let it propagate. No metric, no wrap.
            sw.Stop();
            writer.WriteLine($"✗ cancelled after {sw.Elapsed:hh\\:mm\\:ss}");
            throw;
        }
        catch (Exception ex)
        {
            sw.Stop();

            logger.LogError(ex,
                "Stage [{Index}/{Total}] {Name} failed: {Message}",
                context.StageIndex + 1, context.StageTotal,
                context.Stage.Name, ex.Message);

            writer.WriteLine($"✗ {ex.GetType().Name} after {sw.Elapsed:hh\\:mm\\:ss}");

            context.Metric = new StageMetric
            {
                StageName = context.Stage.Name,
                Duration = sw.Elapsed,
                Success = false,
                RetryCount = 0,
                Error = ex.Message,
            };

            throw new PipelineStageException(context.Stage.Name, ex.Message, ex) { StageName = context.Stage.Name };
        }

        sw.Stop();
        writer.WriteLine($"✓ {sw.Elapsed:hh\\:mm\\:ss}");
        context.Metric ??= new StageMetric
        {
            StageName = context.Stage.Name,
            Duration = sw.Elapsed,
            Success = true,
            RetryCount = 0,
        };
    }
}
