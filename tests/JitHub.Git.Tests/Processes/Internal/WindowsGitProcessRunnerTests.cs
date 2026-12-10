using System.Text;
using JitHub.Git.Processes.Internal;
using JitHub.Git.Tests.TestSupport;
using JitHub.Git.TestSupport;
using Xunit;

namespace JitHub.Git.Tests.Processes.Internal;

[Trait(GitIntegrationSettings.TraitName, GitIntegrationSettings.TraitValue)]
public sealed class WindowsGitProcessRunnerTests
{
    private static readonly TimeSpan RunLimit = TimeSpan.FromSeconds(60);

    private readonly WindowsGitProcessRunner _runner = new(TimeProvider.System);

    [GitIntegrationFact]
    public async Task RunAsync_RunsGitWithoutAWindow()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();

        GitProcessResult result = await Run(Start(repository, ["version"]));

        Assert.Equal(0, result.ExitCode);
        Assert.StartsWith("git version ", Encoding.UTF8.GetString(result.StandardOutput), StringComparison.Ordinal);
        Assert.False(result.WasStopped);
    }

    [GitIntegrationFact]
    public async Task RunAsync_PassesEveryArgumentToGitExactly()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        string[] arguments = WindowsCommandLineTests.Samples;

        GitProcessResult result = await Run(Start(repository, ["rev-parse", "--sq-quote", .. arguments]));

        Assert.Equal(0, result.ExitCode);
        string expected = string.Concat(arguments.Select(static argument => " " + ShellQuote(argument))) + "\n";
        Assert.Equal(expected, Encoding.UTF8.GetString(result.StandardOutput));
    }

    [GitIntegrationFact]
    public async Task RunAsync_WritesStandardInputAndReadsLargeOutput()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        byte[] content = new byte[8 * 1024 * 1024];
        new Random(20261209).NextBytes(content);

        GitProcessResult written = await Run(Start(repository, ["hash-object", "-w", "--stdin"], input: content));
        string objectId = Encoding.ASCII.GetString(written.StandardOutput).Trim();
        GitProcessResult read = await Run(Start(repository, ["cat-file", "blob", objectId]));

        Assert.Equal(0, written.ExitCode);
        Assert.Equal(0, read.ExitCode);
        Assert.False(read.OutputTruncated);
        Assert.Equal(content, read.StandardOutput);
    }

    [GitIntegrationFact]
    public async Task RunAsync_StopsAtTheOutputLimit()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();

        GitProcessResult result = await Run(Start(repository, ["rev-parse", "--sq-quote", new string('x', 20_000)], outputLimit: 1000));

        Assert.True(result.OutputTruncated);
        Assert.True(result.StandardOutput.Length <= 1000);
    }

    [GitIntegrationFact]
    public async Task RunAsync_StopsGitAndEveryProgramItStartedWhenCancelled()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        string started = repository.ScratchPath("started");
        string finished = repository.ScratchPath("finished");
        using CancellationTokenSource cancel = new();

        Task<GitProcessResult> run = _runner.RunAsync(Start(repository, SlowAlias(started, finished)), cancel.Token);
        await FileWaiter.WaitForAsync(started);
        await cancel.CancelAsync();
        GitProcessResult result = await run.WaitAsync(RunLimit);

        Assert.True(result.WasStopped);
        Assert.True(result.CancellationRequested);
        Assert.False(result.TimedOut);
        await Task.Delay(TimeSpan.FromSeconds(6));
        Assert.False(File.Exists(finished));
    }

    [GitIntegrationFact]
    public async Task RunAsync_StopsGitAtItsTimeLimit()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        string started = repository.ScratchPath("started");
        string finished = repository.ScratchPath("finished");

        GitProcessResult result = await Run(Start(repository, SlowAlias(started, finished), timeout: TimeSpan.FromSeconds(1)));

        Assert.True(result.WasStopped);
        Assert.True(result.TimedOut);
        Assert.False(result.CancellationRequested);
    }

    [GitIntegrationFact]
    public async Task RunAsync_LetsAChangeFinishAfterCancellationAndDeletesItsOutputFiles()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();
        string started = repository.ScratchPath("started");
        string finished = repository.ScratchPath("finished");
        string outputDirectory = Path.Combine(repository.Root, "output");
        Directory.CreateDirectory(outputDirectory);
        GitProcessStartInfo start = Start(repository, SlowAlias(started, finished), GitWorkKind.Change, filesIn: outputDirectory);
        using CancellationTokenSource cancel = new();

        Task<GitProcessResult> run = _runner.RunAsync(start, cancel.Token);
        await FileWaiter.WaitForAsync(started);
        await cancel.CancelAsync();
        GitProcessResult result = await run.WaitAsync(RunLimit);

        Assert.Equal(0, result.ExitCode);
        Assert.False(result.WasStopped);
        Assert.True(result.CancellationRequested);
        Assert.True(File.Exists(finished));
        Assert.Equal("finished\n", Encoding.UTF8.GetString(result.StandardOutput).Replace("\r\n", "\n", StringComparison.Ordinal));
        Assert.Empty(Directory.GetFiles(outputDirectory));
    }

    [GitIntegrationFact]
    public async Task RunAsync_ReadsErrorOutputSeparately()
    {
        using TemporaryGitRepository repository = TemporaryGitRepository.Create();

        GitProcessResult result = await Run(Start(repository, ["rev-parse", "--verify", "does-not-exist"]));

        Assert.NotEqual(0, result.ExitCode);
        Assert.Empty(result.StandardOutput);
        Assert.NotEmpty(result.StandardError);
    }

    private static string[] SlowAlias(string started, string finished) =>
    [
        "-c",
        $"alias.slow=!echo started > '{started}'; sleep 4; echo finished > '{finished}'; echo finished",
        "slow",
    ];

    private static string ShellQuote(string argument) =>
        "'" + argument.Replace("'", "'\\''", StringComparison.Ordinal).Replace("!", "'\\!'", StringComparison.Ordinal) + "'";

    /// <summary>A start request; with <paramref name="filesIn"/>, output goes to files and Git may finish.</summary>
    private static GitProcessStartInfo Start(
        TemporaryGitRepository repository,
        string[] arguments,
        GitWorkKind kind = GitWorkKind.Read,
        byte[]? input = null,
        int outputLimit = GitProcessStartInfo.DefaultOutputLimit,
        TimeSpan? timeout = null,
        string? filesIn = null) => new()
    {
        ExecutablePath = GitIntegrationSettings.ExecutablePath,
        Arguments = ["--no-pager", .. arguments],
        WorkingDirectory = repository.Path,
        Environment = GitEnvironmentBuilder.Build(repository.CreateHostEnvironment(), kind, GitWorkSettings.For(kind, approvedDirectory: null)),
        StandardInput = input,
        OutputLimit = outputLimit,
        Timeout = timeout,
        OutputMode = filesIn is null ? GitOutputMode.Pipes : GitOutputMode.Files,
        OutputDirectory = filesIn,
        StopBehavior = filesIn is null ? GitStopBehavior.StopProcessTree : GitStopBehavior.LetFinish,
    };

    private Task<GitProcessResult> Run(GitProcessStartInfo start) => _runner.RunAsync(start, CancellationToken.None).WaitAsync(RunLimit);
}
