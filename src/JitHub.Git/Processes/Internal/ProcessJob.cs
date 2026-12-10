using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace JitHub.Git.Processes.Internal;

/// <summary>
/// A Windows job that holds Git and every program it starts, so stopping the job stops all of
/// them. A job that stops on close also stops them if JitHub ends.
/// </summary>
internal sealed unsafe class ProcessJob : IDisposable
{
    private const uint StoppedExitCode = 1;

    private readonly SafeKernelHandle _handle;

    private ProcessJob(SafeKernelHandle handle)
    {
        _handle = handle;
    }

    public static ProcessJob Create(bool stopOnClose)
    {
        SafeKernelHandle handle = NativeMethods.CreateJobObject(0, null);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw new Win32Exception(error);
        }

        // A crash dialog would leave Git waiting with no window to answer it.
        NativeMethods.JobObjectExtendedLimitInformation limits = default;
        limits.BasicLimitInformation.LimitFlags = NativeMethods.JobObjectLimitDieOnUnhandledException
            | (stopOnClose ? NativeMethods.JobObjectLimitKillOnJobClose : 0);
        if (!NativeMethods.SetInformationJobObject(
                handle,
                NativeMethods.JobObjectExtendedLimitInformationClass,
                &limits,
                (uint)sizeof(NativeMethods.JobObjectExtendedLimitInformation)))
        {
            int error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw new Win32Exception(error);
        }

        return new ProcessJob(handle);
    }

    public void Assign(SafeWaitHandle process)
    {
        if (!NativeMethods.AssignProcessToJobObject(_handle, process))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    /// <summary>Stops every program in the job.</summary>
    /// <returns>False when Windows refused, for example because the job had already ended.</returns>
    public bool Stop() => NativeMethods.TerminateJobObject(_handle, StoppedExitCode);

    /// <summary>Whether any program in the job is still running.</summary>
    public bool HasRunningPrograms()
    {
        NativeMethods.JobObjectBasicAccountingInformation accounting = default;
        if (!NativeMethods.QueryInformationJobObject(
                _handle,
                NativeMethods.JobObjectBasicAccountingInformationClass,
                &accounting,
                (uint)sizeof(NativeMethods.JobObjectBasicAccountingInformation),
                0))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        return accounting.ActiveProcesses > 0;
    }

    public void Dispose() => _handle.Dispose();
}
