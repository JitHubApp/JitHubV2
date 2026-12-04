using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.Accounts;
using JitHub.Core.Services.Authentication;

namespace JitHub.Core.ViewModels.Notifications;

/// <summary>
/// The account the Notifications page works for: its GitHub token and the
/// partition its inbox is filed under. Each read follows the account signed in now.
/// </summary>
internal sealed class NotificationAccountSession
{
    private const string PublicPartition = "public";
    private const string UnknownPartition = "current";

    private readonly IAuthService _authService;
    private readonly IAccountService _accountService;

    public NotificationAccountSession(IAuthService authService, IAccountService accountService)
    {
        _authService = authService;
        _accountService = accountService;
    }

    /// <summary>The partition for account work, or null when there is no token.</summary>
    public string? Partition => TryGet(out _, out string userId) ? userId : null;

    private long ActiveAccount => _authService.AuthenticatedUser?.Id ?? _accountService.GetUser();

    /// <summary>Renews the saved account's token when it is about to expire.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        long accountId = ActiveAccount;
        if (accountId > 0)
        {
            await _authService.GetValidTokenAsync(accountId, cancellationToken);
        }
    }

    /// <summary>Reads the current token and partition; returns false when there is no token.</summary>
    public bool TryGet(out string token, out string userId)
    {
        long accountId = ActiveAccount;
        token = _authService.GetToken(accountId) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(token))
        {
            userId = string.Empty;
            return false;
        }

        userId = GitHubAuthenticationConstants.IsPublicAccessToken(token)
            ? PublicPartition
            : accountId > 0 ? accountId.ToString(CultureInfo.InvariantCulture) : UnknownPartition;
        return true;
    }
}
