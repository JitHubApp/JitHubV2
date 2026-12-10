namespace JitHub.Git.Tests.TestSupport;

/// <summary>Waits for a marker file that a Git hook or alias writes.</summary>
internal static class FileWaiter
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    public static async Task WaitForAsync(string path)
    {
        using CancellationTokenSource limit = new(Limit);
        while (!File.Exists(path))
        {
            await Task.Delay(50, limit.Token);
        }
    }
}
