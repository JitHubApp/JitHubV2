using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace JitHub.Git.Processes.Internal;

/// <summary>
/// Sends a program's output to a file in JitHub's private cache, then reads at most the limit
/// and deletes the file. Commands that run hooks use files: in testing, closing the app while
/// a commit wrote to pipes let Git skip a hook that should have rejected it.
/// </summary>
/// <remarks>
/// The program's handle doesn't allow deleting the file, so a file still open by a program
/// the command started stays until <see cref="OutputFileJanitor"/> removes it later.
/// The files can hold private information. They are never logged.
/// </remarks>
internal sealed unsafe class FileOutputCapture : IOutputCapture
{
    private readonly string _path;
    private readonly int _limit;
    private readonly SafeFileHandle _childHandle;
    private bool _deleted;

    private FileOutputCapture(string path, int limit, SafeFileHandle childHandle)
    {
        _path = path;
        _limit = limit;
        _childHandle = childHandle;
    }

    public nint ChildHandle => _childHandle.DangerousGetHandle();

    public Task LimitReached { get; } = new TaskCompletionSource().Task;

    public static FileOutputCapture Create(string directory, string extension, int limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, Guid.NewGuid().ToString("N") + extension);
        NativeMethods.SecurityAttributes attributes = new()
        {
            Length = (uint)sizeof(NativeMethods.SecurityAttributes),
            InheritHandle = 1,
        };
        SafeFileHandle handle = NativeMethods.CreateFile(
            path,
            NativeMethods.GenericWrite,
            NativeMethods.FileShareRead | NativeMethods.FileShareWrite,
            &attributes,
            NativeMethods.CreateNew,
            NativeMethods.FileAttributeNormal,
            0);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw new Win32Exception(error);
        }

        return new FileOutputCapture(path, limit, handle);
    }

    public void ReleaseChildHandle() => _childHandle.Dispose();

    public Task StartReading() => Task.CompletedTask;

    public CapturedOutput Collect()
    {
        byte[] bytes;
        bool truncated;
        using (FileStream stream = new(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            long length = stream.Length;
            bytes = new byte[(int)Math.Min(length, _limit)];
            stream.ReadExactly(bytes);
            truncated = length > _limit;
        }

        TryDeleteFile();
        return new CapturedOutput(bytes, truncated);
    }

    public void Dispose()
    {
        _childHandle.Dispose();
        TryDeleteFile();
    }

    public bool TryDeleteFile()
    {
        if (_deleted)
        {
            return true;
        }

        try
        {
            File.Delete(_path);
            _deleted = true;
        }
        catch (IOException)
        {
            // A program the command started still has the file open. The janitor deletes it
            // at a later startup, after that program has ended.
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above: the file is still open or locked by a program that hasn't ended.
        }

        return _deleted;
    }
}
