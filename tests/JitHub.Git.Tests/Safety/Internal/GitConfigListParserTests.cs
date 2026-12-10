using System.Text;
using JitHub.Git.Safety.Internal;
using Xunit;

namespace JitHub.Git.Tests.Safety.Internal;

public sealed class GitConfigListParserTests
{
    [Fact]
    public void Parse_ReadsScopeOriginNameAndValue()
    {
        byte[] output = Encoding.UTF8.GetBytes(
            "system\0file:C:/Program Files/Git/etc/gitconfig\0core.autocrlf\ntrue\0"
            + "local\0file:.git/config\0core.bare\nfalse\0"
            + "local\0file:.git/config\0filter.x.required\0"
            + "local\0file:.git/config\0alias.two\nfirst line\nsecond line\0"
            + "local\0file:.git/config\0user.name\nNaïve 名前\0");

        IReadOnlyList<GitConfigEntry> entries = GitConfigListParser.Parse(output);

        Assert.Equal(
            [
                new GitConfigEntry("system", "file:C:/Program Files/Git/etc/gitconfig", "core.autocrlf", "true"),
                new GitConfigEntry("local", "file:.git/config", "core.bare", "false"),
                new GitConfigEntry("local", "file:.git/config", "filter.x.required", null),
                new GitConfigEntry("local", "file:.git/config", "alias.two", "first line\nsecond line"),
                new GitConfigEntry("local", "file:.git/config", "user.name", "Naïve 名前"),
            ],
            entries);
    }

    [Fact]
    public void Parse_ReadsEmptyOutput()
    {
        Assert.Empty(GitConfigListParser.Parse([]));
    }

    [Theory]
    [InlineData("local\0file:.git/config\0core.bare\nfalse")]
    [InlineData("local\0file:.git/config")]
    [InlineData("local")]
    [InlineData("local\0file:.git/config\0\nvalue\0")]
    public void Parse_RefusesMalformedOutput(string text)
    {
        Assert.Throws<FormatException>(() => GitConfigListParser.Parse(Encoding.UTF8.GetBytes(text)));
    }
}
