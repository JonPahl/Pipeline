namespace greyGhoul.pipeline.exceptions;

/// <summary>
/// Represents a non-recoverable error encountered during a pipeline stage execution.
/// </summary>
/// <example><![CDATA[throw new PipelineStageException("Stage failed.", ex);]]></example>
[Serializable]
public sealed class PipelineStageException : Exception
{
    /// <summary>Gets the name of the pipeline stage that caused this exception.</summary>
    /// <example><![CDATA[string n = ex.StageName; // "Embedding vectors"]]></example>
    public required string StageName { get; init; }

    /// <summary>Initializes a new instance with the default system-supplied message.</summary>
    /// <example><![CDATA[throw new PipelineStageException();]]></example>
    public PipelineStageException() : this("An error occurred during pipeline stage execution.", innerException: null)
    {
    }

    /// <summary>Initializes a new instance with a custom error message.</summary>
    /// <param name="message">The error message describing the failure.</param>
    /// <param name="innerException">The original exception that caused the failure, if any.</param>
    /// <example><![CDATA[throw new PipelineStageException("Bad input.");]]></example>
    public PipelineStageException(string? message, Exception? innerException = null) : base(message, innerException) => StageName = string.Empty;

    /// <summary>Creates an exception tied to a specific stage.</summary>
    /// <param name="stageName">The name of the pipeline stage that caused the failure.</param>
    /// <param name="message">Optional description of the error.</param>
    /// <param name="inner">The original exception that triggered this one.</param>
    /// <example><![CDATA[throw new("Parse", "Bad file", ex);]]></example>
    public PipelineStageException(string stageName, string? message, Exception? inner = null) : base(message, inner) => StageName = stageName;

    public PipelineStageException(string stageName)
    {
        StageName = stageName;
    }
}
