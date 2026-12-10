namespace JitHub.Git.Processes.Internal;

/// <summary>Collects one of a started program's output streams.</summary>
internal interface IOutputCapture : IDisposable
{
    /// <summary>The inheritable handle the program writes to.</summary>
    nint ChildHandle { get; }

    /// <summary>Completes when the output passes its limit. Only pipes complete it.</summary>
    Task LimitReached { get; }

    /// <summary>Closes JitHub's copy of the program's handle once the program has it.</summary>
    void ReleaseChildHandle();

    /// <summary>Starts reading. The task ends when every writer has closed the stream.</summary>
    Task StartReading();

    /// <summary>
    /// Returns what was collected, after the program ended and reading finished, and deletes the
    /// output file if there is one and nothing holds it open.
    /// </summary>
    CapturedOutput Collect();

    /// <summary>Deletes the output file if there is one.</summary>
    /// <returns>Whether no output file is left.</returns>
    bool TryDeleteFile();
}
