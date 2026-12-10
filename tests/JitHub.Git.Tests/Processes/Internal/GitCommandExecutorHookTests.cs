using JitHub.Git.Processes.Internal;
using JitHub.Git.Tests.TestSupport;
using JitHub.Git.TestSupport;
using Xunit;

namespace JitHub.Git.Tests.Processes.Internal;

/// <summary>How each kind of work treats the repository's hooks, with the real Git.</summary>
[Trait(GitIntegrationSettings.TraitName, GitIntegrationSettings.TraitValue)]
public sealed class GitCommandExecutorHookTests
{
    private static readonly TimeSpan RunLimit = TimeSpan.FromSeconds(60);

    [GitIntegrationFact]
    public async Task Background_RunsNoHooks()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        string marker = repository.ScratchPath("hook-ran");
        WriteHook(repository, "pre-commit", $"echo ran > '{marker}'");

        GitProcessResult result = await Run(repository, GitWorkKind.Background, CancellationToken.None, "commit", "--allow-empty", "--message", "background");

        Assert.Equal(0, result.ExitCode);
        Assert.False(File.Exists(marker));
    }

    [GitIntegrationFact]
    public async Task Change_RunsHooks()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        string marker = repository.ScratchPath("hook-ran");
        WriteHook(repository, "pre-commit", $"echo ran > '{marker}'");

        GitProcessResult result = await Run(repository, GitWorkKind.Change, CancellationToken.None, "commit", "--allow-empty", "--message", "change");

        Assert.Equal(0, result.ExitCode);
        Assert.True(File.Exists(marker));
    }

    [GitIntegrationFact]
    public async Task Change_FinishesASlowHookAfterCancellationAndLeavesNoOutputFiles()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        string started = repository.ScratchPath("started");
        string finished = repository.ScratchPath("finished");
        WriteHook(repository, "pre-commit", $"echo started > '{started}'\nsleep 3\necho finished > '{finished}'");
        using CancellationTokenSource cancel = new();

        Task<GitProcessResult> run = Run(repository, GitWorkKind.Change, cancel.Token, "commit", "--allow-empty", "--message", "slow");
        await FileWaiter.WaitForAsync(started);
        await cancel.CancelAsync();
        GitProcessResult result = await run;

        Assert.Equal(0, result.ExitCode);
        Assert.True(result.CancellationRequested);
        Assert.True(File.Exists(finished));
        Assert.Equal("slow", repository.Git("log", "-1", "--format=%s").Trim());
        Assert.Empty(Directory.GetFiles(Path.Combine(repository.Root, "output")));
    }

    [GitIntegrationFact]
    public async Task Read_StopsAHookWhenCancelled()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        string started = repository.ScratchPath("started");
        string finished = repository.ScratchPath("finished");
        WriteHook(repository, "pre-commit", $"echo started > '{started}'\nsleep 4\necho finished > '{finished}'");
        using CancellationTokenSource cancel = new();

        // A push or user fetch runs hooks but may be stopped; a commit stands in for it here.
        Task<GitProcessResult> run = TestEngines.Real(repository).Executor.RunAsync(
            new GitCommandRequest
            {
                Kind = GitWorkKind.Read,
                WorkingDirectory = repository.Path,
                Arguments = ["commit", "--allow-empty", "--message", "stopped"],
                RunsHooks = true,
            },
            cancel.Token);
        await FileWaiter.WaitForAsync(started);
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(RunLimit));
        await Task.Delay(TimeSpan.FromSeconds(6));
        Assert.False(File.Exists(finished));
        Assert.Empty(Directory.GetFiles(Path.Combine(repository.Root, "output")));
    }

    private static void WriteHook(TemporaryGitRepository repository, string name, string script) =>
        repository.WriteFile(Path.Combine(".git", "hooks", name), "#!/bin/sh\n" + script + "\n");

    private static Task<GitProcessResult> Run(TemporaryGitRepository repository, GitWorkKind kind, CancellationToken cancellationToken, params string[] arguments)
    {
        Directory.CreateDirectory(Path.Combine(repository.Root, "output"));
        return TestEngines.Real(repository).Executor.RunAsync(
            new GitCommandRequest { Kind = kind, WorkingDirectory = repository.Path, Arguments = arguments },
            cancellationToken).WaitAsync(RunLimit);
    }
}
