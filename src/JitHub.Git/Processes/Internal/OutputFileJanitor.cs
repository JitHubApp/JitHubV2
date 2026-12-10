namespace JitHub.Git.Processes.Internal;

/// <summary>Deletes output files left behind by commands that have ended.</summary>
internal static class OutputFileJanitor
{
    public const string OutputExtension = ".out";
    public const string ErrorExtension = ".err";

    /// <summary>
    /// Deletes every output file no program still has open. Call it at startup, before
    /// running commands: a running command's files are deleted only once it ends.
    /// </summary>
    /// <returns>How many files were deleted.</returns>
    public static int DeleteFinished(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return 0;
        }

        int deleted = 0;
        foreach (string file in Directory.EnumerateFiles(directory))
        {
            string extension = Path.GetExtension(file);
            if (!extension.Equals(OutputExtension, StringComparison.OrdinalIgnoreCase)
                && !extension.Equals(ErrorExtension, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                File.Delete(file);
                deleted++;
            }
            catch (IOException)
            {
                // A program from a command that outlived JitHub still has it open.
                // A later startup deletes it.
            }
            catch (UnauthorizedAccessException)
            {
                // Same as above: still open or locked by a program that hasn't ended.
            }
        }

        return deleted;
    }
}
