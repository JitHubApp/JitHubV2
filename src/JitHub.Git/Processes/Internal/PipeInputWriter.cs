using System.IO.Pipes;

namespace JitHub.Git.Processes.Internal;

/// <summary>
/// Gives a program its input through a pipe, then closes it so the program reads the end.
/// A program with no input reads the end at once.
/// </summary>
internal sealed class PipeInputWriter : IDisposable
{
    private readonly AnonymousPipeServerStream _pipe = new(PipeDirection.Out, HandleInheritability.Inheritable);

    public nint ChildHandle => _pipe.ClientSafePipeHandle.DangerousGetHandle();

    public void ReleaseChildHandle() => _pipe.DisposeLocalCopyOfClientHandle();

    public Task WriteAndCloseAsync(ReadOnlyMemory<byte> input) => Task.Factory.StartNew(
        () =>
        {
            try
            {
                if (!input.IsEmpty)
                {
                    _pipe.Write(input.Span);
                }
            }
            catch (IOException)
            {
                // The program ended before reading all of its input. Its exit code reports
                // whether that was a problem.
            }
            finally
            {
                _pipe.Dispose();
            }
        },
        CancellationToken.None,
        TaskCreationOptions.LongRunning,
        TaskScheduler.Default);

    public void Dispose() => _pipe.Dispose();
}
