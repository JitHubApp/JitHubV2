using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace JitHub.Git.Processes.Internal;

/// <summary>
/// A program started with <c>CreateProcessW</c>, without a console window, inside a job, and
/// sharing only its three standard handles.
/// </summary>
internal sealed class ChildProcess : IDisposable
{
    private const uint StartFailedExitCode = 1;

    private readonly SafeWaitHandle _process;

    private ChildProcess(SafeWaitHandle process)
    {
        _process = process;
    }

    /// <summary>
    /// Starts the program suspended, adds it to <paramref name="job"/>, then lets it run, so
    /// nothing it starts can run outside the job.
    /// </summary>
    public static ChildProcess Start(
        string executablePath,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        StandardHandles handles,
        ProcessJob job)
    {
        NativeMethods.ProcessInformation information = CreateSuspended(
            executablePath,
            WindowsCommandLine.Build(executablePath, arguments),
            workingDirectory,
            BuildEnvironmentBlock(environment),
            handles);

        SafeWaitHandle process = new(information.Process, ownsHandle: true);
        using SafeKernelHandle thread = new(information.Thread);
        try
        {
            job.Assign(process);
            if (NativeMethods.ResumeThread(thread) == NativeMethods.ResumeThreadFailed)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }
        catch
        {
            // The program never ran. Stop it so a suspended process isn't left behind.
            NativeMethods.TerminateProcess(process, StartFailedExitCode);
            process.Dispose();
            throw;
        }

        return new ChildProcess(process);
    }

    /// <summary>
    /// Creates the process suspended, sharing only <paramref name="handles"/>. The command line
    /// buffer is writable because <c>CreateProcessW</c> may change it.
    /// </summary>
    private static unsafe NativeMethods.ProcessInformation CreateSuspended(
        string executablePath,
        string commandLine,
        string workingDirectory,
        string environmentBlock,
        StandardHandles handles)
    {
        char[] commandLineBuffer = (commandLine + '\0').ToCharArray();
        nint[] inherited = [handles.Input, handles.Output, handles.Error];

        nint attributeListSize = 0;
        NativeMethods.InitializeProcThreadAttributeList(0, 1, 0, ref attributeListSize);
        nint attributeList = Marshal.AllocHGlobal(attributeListSize);
        nint handleList = Marshal.AllocHGlobal(nint.Size * inherited.Length);
        NativeMethods.ProcessInformation information = default;
        try
        {
            if (!NativeMethods.InitializeProcThreadAttributeList(attributeList, 1, 0, ref attributeListSize))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            try
            {
                Marshal.Copy(inherited, 0, handleList, inherited.Length);
                if (!NativeMethods.UpdateProcThreadAttribute(
                        attributeList,
                        0,
                        NativeMethods.ProcThreadAttributeHandleList,
                        handleList,
                        nint.Size * inherited.Length,
                        0,
                        0))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError());
                }

                NativeMethods.StartupInfoEx startupInfo = default;
                startupInfo.StartupInfo.Size = (uint)sizeof(NativeMethods.StartupInfoEx);
                startupInfo.StartupInfo.Flags = NativeMethods.StartfUseStdHandles;
                startupInfo.StartupInfo.StandardInput = handles.Input;
                startupInfo.StartupInfo.StandardOutput = handles.Output;
                startupInfo.StartupInfo.StandardError = handles.Error;
                startupInfo.AttributeList = attributeList;

                const uint flags = NativeMethods.CreateSuspended
                    | NativeMethods.CreateNoWindow
                    | NativeMethods.CreateUnicodeEnvironment
                    | NativeMethods.ExtendedStartupInfoPresent;
                fixed (char* commandLinePointer = commandLineBuffer)
                fixed (char* environmentPointer = environmentBlock)
                {
                    if (!NativeMethods.CreateProcess(
                            executablePath,
                            commandLinePointer,
                            null,
                            null,
                            inheritHandles: true,
                            flags,
                            environmentPointer,
                            workingDirectory,
                            &startupInfo,
                            &information))
                    {
                        throw new Win32Exception(Marshal.GetLastPInvokeError());
                    }
                }
            }
            finally
            {
                NativeMethods.DeleteProcThreadAttributeList(attributeList);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(handleList);
            Marshal.FreeHGlobal(attributeList);
        }

        return information;
    }

    public async Task WaitForExitAsync()
    {
        bool added = false;
        _process.DangerousAddRef(ref added);
        try
        {
            using ExitWaitHandle waitHandle = new(new SafeWaitHandle(_process.DangerousGetHandle(), ownsHandle: false));
            TaskCompletionSource exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
            RegisteredWaitHandle registration = ThreadPool.RegisterWaitForSingleObject(
                waitHandle,
                static (state, _) => ((TaskCompletionSource)state!).TrySetResult(),
                exited,
                Timeout.Infinite,
                executeOnlyOnce: true);
            try
            {
                await exited.Task.ConfigureAwait(false);
            }
            finally
            {
                registration.Unregister(null);
            }
        }
        finally
        {
            if (added)
            {
                _process.DangerousRelease();
            }
        }
    }

    public int GetExitCode()
    {
        if (!NativeMethods.GetExitCodeProcess(_process, out uint exitCode))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        return unchecked((int)exitCode);
    }

    public void Dispose() => _process.Dispose();

    /// <summary>
    /// Builds a Unicode environment block: each <c>name=value</c> ends with a null character,
    /// and the block ends with another. Windows expects the names sorted.
    /// </summary>
    internal static string BuildEnvironmentBlock(IReadOnlyDictionary<string, string> environment)
    {
        StringBuilder block = new();
        foreach (KeyValuePair<string, string> variable in environment.OrderBy(static pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (variable.Key.Length == 0
                || variable.Key.Contains('=', StringComparison.Ordinal)
                || variable.Key.Contains('\0', StringComparison.Ordinal)
                || variable.Value.Contains('\0', StringComparison.Ordinal))
            {
                throw new ArgumentException("An environment variable has an invalid name or value.", nameof(environment));
            }

            block.Append(variable.Key).Append('=').Append(variable.Value).Append('\0');
        }

        return block.Append('\0').ToString();
    }

    /// <summary>A wait handle over the process handle, used only to wait for it to end.</summary>
    private sealed class ExitWaitHandle : WaitHandle
    {
        public ExitWaitHandle(SafeWaitHandle handle)
        {
            SafeWaitHandle = handle;
        }
    }
}
