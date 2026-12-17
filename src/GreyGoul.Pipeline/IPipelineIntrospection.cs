namespace greyGhoul.pipeline;

/// <summary>
/// Read-only snapshot accessor. Implemented by <see cref="PipelineRunner{TContext}"/>
/// but invisible to consumers; only same-assembly extensions may use it. </summary>
/// <typeparam name="TContext">The context type flowing through the pipeline. Must be a reference type.</typeparam>
public interface IPipelineIntrospection<TContext>
{
    /// <summary>Immutable snapshot of current stage names in execution order.</summary>
    /// <example><![CDATA[var names = (runner as IPipelineIntrospection<MyCtx>)!.StageNames;]]></example>
    IReadOnlyList<string> StageNames { get; }

    /// <summary>Removes all registered stages. Intended for unit-test teardown only.</summary>
    /// <example><![CDATA[(runner as IPipelineIntrospection&lt;MyCtx&gt;).ClearStages();]]></example>
    void ClearStages();
}
