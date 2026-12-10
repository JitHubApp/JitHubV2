using JitHub.Git.Redaction;
using Xunit;

namespace JitHub.Git.Tests.Redaction;

public sealed class GitOutputRedactorTests
{
    [Theory]
    [InlineData("fatal: unable to access 'https://user:hunter2@github.com/o/r.git/'", "fatal: unable to access 'https://***@github.com/o/r.git/'")]
    [InlineData("remote: https://oauth2:abc123@gitlab.example.com/o/r", "remote: https://***@gitlab.example.com/o/r")]
    [InlineData("From ssh://git@example.com/o/r", "From ssh://***@example.com/o/r")]
    [InlineData("Authorization: Basic dXNlcjpwYXNz", "Authorization: ***")]
    [InlineData("> proxy-authorization: Negotiate abc\r\nnext", "> proxy-authorization: ***\r\nnext")]
    [InlineData("token is Bearer abcdefghijklmnopqrstuvwxyz0123", "token is Bearer ***")]
    [InlineData("used ghp_0123456789abcdefghijABCDEFGHIJ012345 here", "used *** here")]
    [InlineData("github_pat_11ABCDEFG0123456789_abcdefghijklmnopqrstuvwxyz", "***")]
    [InlineData("glpat-abcdefghijklmnopqrst", "***")]
    public void Redact_RemovesCredentials(string text, string expected)
    {
        Assert.Equal(expected, GitOutputRedactor.Redact(text));
    }

    [Theory]
    [InlineData("fatal: repository 'https://github.com/o/r.git/' not found")]
    [InlineData("git@github.com: Permission denied (publickey).")]
    [InlineData("Bearer of bad news")]
    [InlineData("error: pathspec 'ghp_short' did not match any file(s) known to git")]
    [InlineData("Merge branch 'feature/authorization-flow'")]
    [InlineData("")]
    public void Redact_LeavesOrdinaryOutputAlone(string text)
    {
        Assert.Equal(text, GitOutputRedactor.Redact(text));
    }
}
