namespace JitHub.Git;

/// <summary>Settings for running Git.</summary>
public sealed class GitEngineOptions
{
    /// <summary>Creates the settings.</summary>
    /// <param name="outputDirectory">
    /// A folder in JitHub's private cache for the output of commands that run hooks. The files
    /// can hold private information; JitHub deletes each one when its command ends.
    /// </param>
    public GitEngineOptions(string outputDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        if (!Path.IsPathFullyQualified(outputDirectory))
        {
            throw new ArgumentException("The output folder must be fully qualified.", nameof(outputDirectory));
        }

        OutputDirectory = outputDirectory;
    }

    /// <summary>The folder for the output of commands that run hooks.</summary>
    public string OutputDirectory { get; }

    /// <summary>The clock for time limits.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>How long automatic status and fetch may run before Git is stopped.</summary>
    public TimeSpan BackgroundTimeout { get; init; } = TimeSpan.FromSeconds(10);
}
