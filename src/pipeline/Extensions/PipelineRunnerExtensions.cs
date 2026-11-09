namespace Pipeline.Extensions;

/// <summary>Provides extension helpers for inspecting and resetting a pipeline runner instance.</summary>
public static class PipelineRunnerExtensions
{
    extension<TContext>(IPipelineIntrospection<TContext> runner) where TContext : class
    {
        /// <summary>Returns a read-only snapshot of all registered stage names in execution order.</summary>
        /// <param name="runner">The pipeline runner exposing the introspection interface.</param>
        /// <returns>An immutable list of stage display names.</returns>
        /// <example><![CDATA[var names = runner.GetStageNamesSnapshot();]]></example>
        public IReadOnlyList<string> GetStageNamesSnapshot() => runner.StageNames;

        /// <summary>Removes all registered stages from the runner; intended for test teardown.</summary>
        /// <param name="runner">The pipeline runner whose stage list will be emptied.</param>
        /// <example><![CDATA[runner.ClearStagesCore();]]></example>
        public void ClearStagesCore(
    )
    => runner.ClearStages();
    }
}
