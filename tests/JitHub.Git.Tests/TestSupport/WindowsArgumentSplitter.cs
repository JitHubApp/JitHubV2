using System.Runtime.InteropServices;

namespace JitHub.Git.Tests.TestSupport;

/// <summary>Splits a command line the way Windows programs do, with <c>CommandLineToArgvW</c>.</summary>
internal static class WindowsArgumentSplitter
{
    public static string[] Split(string commandLine)
    {
        nint arguments = CommandLineToArgvW(commandLine, out int count);
        if (arguments == 0)
        {
            throw new InvalidOperationException("CommandLineToArgvW failed.");
        }

        try
        {
            string[] result = new string[count];
            for (int index = 0; index < count; index++)
            {
                result[index] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(arguments, index * nint.Size))!;
            }

            return result;
        }
        finally
        {
            LocalFree(arguments);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CommandLineToArgvW(string commandLine, out int count);

    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);
}
