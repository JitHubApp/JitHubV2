using JitHub.Core.Services.Accounts;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>An account service that remembers one saved user.</summary>
internal sealed class FixedAccountService : IAccountService
{
    public long UserId { get; set; } = 42;

    public long GetUser() => UserId;

    public void SaveUser(long userId) => UserId = userId;

    public void RemoveUser() => UserId = 0;
}
