namespace JitHub.Git.Processes.Internal;

/// <summary>
/// Runs Git with <c>CreateProcessW</c> inside a Windows job, without a shell or console window.
/// <c>System.Diagnostics.Process</c> can't add a program to a job before it runs, or limit
/// which handles it inherits.
/// </summary>
internal sealed class WindowsGitProcessRunner : IGitProcessRunner
{
    /// <summary>How long to wait for output after Git ends, while programs it started finish.</summary>
    private static readonly TimeSpan OutputDrainGrace = TimeSpan.FromSeconds(2);

    /// <summary>How long to wait for stopped programs to end and close the output files.</summary>
    private static readonly TimeSpan StopGrace = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan StopCheckInterval = TimeSpan.FromMilliseconds(10);

    private readonly TimeProvider _timeProvider;

    public WindowsGitProcessRunner(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    public async Task<GitProcessResult> RunAsync(GitProcessStartInfo startInfo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        startInfo.Validate();
        cancellationToken.ThrowIfCancellationRequested();

        bool mayStop = startInfo.StopBehavior == GitStopBehavior.StopProcessTree;
        using ProcessJob job = ProcessJob.Create(stopOnClose: mayStop);
        using PipeInputWriter input = new();
        using IOutputCapture output = CreateCapture(startInfo, OutputFileJanitor.OutputExtension, startInfo.OutputLimit);
        using IOutputCapture error = CreateCapture(startInfo, OutputFileJanitor.ErrorExtension, startInfo.ErrorLimit);

        ChildProcess process;
        try
        {
            process = ChildProcess.Start(
                startInfo.ExecutablePath,
                startInfo.Arguments,
                startInfo.WorkingDirectory,
                startInfo.Environment,
                new StandardHandles(input.ChildHandle, output.ChildHandle, error.ChildHandle),
                job);
        }
        finally
        {
            input.ReleaseChildHandle();
            output.ReleaseChildHandle();
            error.ReleaseChildHandle();
        }

        using (process)
        {
            Task writing = input.WriteAndCloseAsync(startInfo.StandardInput);
            Task reading = Task.WhenAll(output.StartReading(), error.StartReading());
            Task exited = process.WaitForExitAsync();

            using CancellationTokenSource timeout = startInfo.Timeout is { } limit
                ? new CancellationTokenSource(limit, _timeProvider)
                : new CancellationTokenSource();
            bool wasStopped = mayStop
                && await StopUnlessExitedAsync(exited, job, output, error, cancellationToken, timeout.Token).ConfigureAwait(false);

            await exited.ConfigureAwait(false);
            bool leftoversStopped = await WaitForOutputAsync(reading, job).ConfigureAwait(false);
            await writing.ConfigureAwait(false);
            bool anyStopped = wasStopped || leftoversStopped;
            if (anyStopped)
            {
                await WaitForStoppedProgramsAsync(job).ConfigureAwait(false);
            }

            CapturedOutput standardOutput = output.Collect();
            CapturedOutput standardError = error.Collect();
            if (anyStopped)
            {
                await DeleteStoppedOutputFilesAsync(output, error).ConfigureAwait(false);
            }

            return new GitProcessResult(
                process.GetExitCode(),
                standardOutput,
                standardError,
                wasStopped,
                timedOut: wasStopped && timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested,
                cancellationRequested: cancellationToken.IsCancellationRequested);
        }
    }

    /// <summary>
    /// Waits until Git ends, or stops it and every program it started when the caller cancels,
    /// the time limit passes or the output passes its limit.
    /// </summary>
    /// <returns>Whether Git was stopped.</returns>
    private static async Task<bool> StopUnlessExitedAsync(
        Task exited,
        ProcessJob job,
        IOutputCapture output,
        IOutputCapture error,
        CancellationToken cancellationToken,
        CancellationToken timeout)
    {
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout);
        TaskCompletionSource stopRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration registration = stop.Token.Register(
            static state => ((TaskCompletionSource)state!).TrySetResult(),
            stopRequested);

        await Task.WhenAny(exited, stopRequested.Task, output.LimitReached, error.LimitReached).ConfigureAwait(false);
        if (exited.IsCompleted)
        {
            return false;
        }

        job.Stop();
        return true;
    }

    /// <summary>Waits for the rest of the output after Git ends.</summary>
    /// <returns>Whether programs Git left running had to be stopped.</returns>
    private async Task<bool> WaitForOutputAsync(Task reading, ProcessJob job)
    {
        bool stopped = false;
        if (!reading.IsCompleted)
        {
            // Programs Git started can still hold the output pipes after Git ends.
            await Task.WhenAny(reading, Task.Delay(OutputDrainGrace, _timeProvider)).ConfigureAwait(false);
            if (!reading.IsCompleted)
            {
                // Only stoppable work uses pipes (see GitProcessStartInfo.Validate).
                stopped = job.Stop();
            }
        }

        await reading.ConfigureAwait(false);
        return stopped;
    }

    /// <summary>Waits a short time for stopped programs to end, so their output is complete.</summary>
    private async Task WaitForStoppedProgramsAsync(ProcessJob job)
    {
        long started = _timeProvider.GetTimestamp();
        while (job.HasRunningPrograms() && _timeProvider.GetElapsedTime(started) < StopGrace)
        {
            await Task.Delay(StopCheckInterval, _timeProvider).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// A stopped program leaves the job just before Windows closes its handles, and an output
    /// file can't be deleted while a program holds it. Tries again for a short time; a file
    /// still held after that is left for <see cref="OutputFileJanitor"/>.
    /// </summary>
    private async Task DeleteStoppedOutputFilesAsync(IOutputCapture output, IOutputCapture error)
    {
        long started = _timeProvider.GetTimestamp();
        while (true)
        {
            bool outputDeleted = output.TryDeleteFile();
            bool errorDeleted = error.TryDeleteFile();
            if ((outputDeleted && errorDeleted) || _timeProvider.GetElapsedTime(started) >= StopGrace)
            {
                return;
            }

            await Task.Delay(StopCheckInterval, _timeProvider).ConfigureAwait(false);
        }
    }

    private static IOutputCapture CreateCapture(GitProcessStartInfo startInfo, string extension, int limit) =>
        startInfo.OutputMode == GitOutputMode.Files
            ? FileOutputCapture.Create(startInfo.OutputDirectory!, extension, limit)
            : new PipeOutputCapture(limit);
}
