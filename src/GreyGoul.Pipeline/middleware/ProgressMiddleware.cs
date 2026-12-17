namespace greyGhoul.pipeline.middleware;

/// <summary>Prints stage progress labels and success/failure timing to the console.</summary>
public sealed class ProgressMiddleware<TContext>(IOutputWriter writer) : IPipelineMiddleware<TContext> where TContext : class
{
    /// <summary>Writes the stage label, awaits the next link, then reports duration or error.</summary>
    /// <param name="context">Stage execution context providing index and stage name.</param>
    /// <param name="next">The next middleware link or core stage delegate.</param>
    /// <param name="cancellationToken">Token to detect caller-initiated cancellation.</param>
    /// <exception cref="ArgumentNullException"></exception>
    /// <example><![CDATA[await mw.Invoke(ctx, () => Task.CompletedTask, ct);]]></example>
    public async Task Invoke(StageExecutionContext<TContext> context, Func<Task> next, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.Against.Null(context);
        Guard.Against.Null(next);

        var label = $"[{context.StageIndex + 1}/{context.StageTotal}] {context.Stage.Name}";
        writer.WriteLine($"{label} … ");
        var sw = Stopwatch.StartNew();

        try
        {
            await next().ConfigureAwait(false);
            writer.WriteLine($"✓ {sw.Elapsed:hh\\:mm\\:ss}");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            writer.WriteLine($"✗ cancelled after {sw.Elapsed:hh\\:mm\\:ss}");
            throw;
        }
        catch (Exception ex)
        {
            writer.WriteLine($"✗ {ex.GetType().Name} after {sw.Elapsed:hh\\:mm\\:ss}");
            throw;
        }

        writer.WriteLine();
    }
}
