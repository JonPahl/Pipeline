namespace greyGhoul.pipeline.extensions;

/// <summary>Registers and resolves pipeline runner services in the DI container.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary> Registers a <see cref="PipelineRunner{TContext}"/> and the built-in timing + progress middleware's.</summary>
    /// <param name="services">The service collection to register pipeline types into.</param>
    /// <returns>The same service collection for fluent chaining.</returns>
    /// <example><![CDATA[services.AddPipeline&lt;EmbeddingContext&gt;();]]></example>
    public static IServiceCollection AddPipeline<TContext>(this IServiceCollection services)
        where TContext : class
    {
        services.AddSingleton<IOutputWriter, ConsoleOutputWriter>();
        services.AddSingleton<IPipeline<TContext>, PipelineRunner<TContext>>();
        return services;
    }

    /// <summary>
    /// Resolves (or creates) a fully-configured runner from an existing
    /// <see cref="IServiceProvider"/> — **no extra provider is created**. </summary>
    /// <param name="sp">The service provider from which to resolve the configured runner.</param>
    /// <returns>The concrete <see cref="PipelineRunner{TContext}"/> with default middleware attached.
    /// </returns>
    /// <example> <![CDATA[
    /// using var sp = services.BuildServiceProvider();
    /// var run=sp.GetRequiredService<IPipeline<MyCtx>>()
    /// .AsPipelineRunner(); ]]></example>
    public static PipelineRunner<TContext> GetPipeline<TContext>(this IServiceProvider sp)
        where TContext : class
    {
        var runner = sp.GetRequiredService<IPipeline<TContext>>() as PipelineRunner<TContext>
            ?? throw new InvalidOperationException(
                $"IPipeline<{typeof(TContext).Name}> is not a PipelineRunner.");

        var logger = sp.GetRequiredService<ILogger<StageTimingMiddleware<TContext>>>();
        var writer = sp.GetRequiredService<IOutputWriter>();

        runner
            .UseMiddleware((ctx, next, ct) => new ExceptionHandlingMiddleware<TContext>(logger, writer).Invoke(ctx, next, ct))
            .UseMiddleware((ctx, next, ct) => new StageTimingMiddleware<TContext>(logger).Invoke(ctx, next, ct))
            .UseMiddleware((ctx, next, ct) => new ProgressMiddleware<TContext>(writer).Invoke(ctx, next, ct));

        return runner;
    }
}
