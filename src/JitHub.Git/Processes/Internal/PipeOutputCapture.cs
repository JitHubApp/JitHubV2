using System.IO.Pipes;

namespace JitHub.Git.Processes.Internal;

/// <summary>
/// Reads a program's output through a pipe as it arrives, keeping at most the limit. Reading
/// ends only when every program holding the pipe has closed it, so pipes are used only for
/// work the runner may stop.
/// </summary>
internal sealed class PipeOutputCapture : IOutputCapture
{
    private const int ChunkSize = 81920;

    private readonly AnonymousPipeServerStream _pipe = new(PipeDirection.In, HandleInheritability.Inheritable);
    private readonly MemoryStream _collected = new();
    private readonly TaskCompletionSource _limitReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly int _limit;
    private bool _truncated;

    public PipeOutputCapture(int limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        _limit = limit;
    }

    public nint ChildHandle => _pipe.ClientSafePipeHandle.DangerousGetHandle();

    public Task LimitReached => _limitReached.Task;

    public void ReleaseChildHandle() => _pipe.DisposeLocalCopyOfClientHandle();

    // Anonymous pipes only support blocking reads, so each one gets its own thread instead of
    // holding a thread pool thread while Git runs.
    public Task StartReading() => Task.Factory.StartNew(
        ReadToEnd,
        CancellationToken.None,
        TaskCreationOptions.LongRunning,
        TaskScheduler.Default);

    public CapturedOutput Collect() => new(_collected.ToArray(), _truncated);

    public bool TryDeleteFile() => true;

    public void Dispose()
    {
        _pipe.Dispose();
        _collected.Dispose();
    }

    private void ReadToEnd()
    {
        byte[] chunk = new byte[ChunkSize];
        int read;
        while ((read = _pipe.Read(chunk, 0, chunk.Length)) > 0)
        {
            int keep = (int)Math.Min(read, _limit - _collected.Length);
            if (keep > 0)
            {
                _collected.Write(chunk, 0, keep);
            }

            if (keep < read)
            {
                // Keep reading so the writer isn't blocked; the runner stops the program.
                _truncated = true;
                _limitReached.TrySetResult();
            }
        }
    }
}
