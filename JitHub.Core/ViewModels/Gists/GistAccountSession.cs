using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.Accounts;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.ViewModels.Gists;

/// <summary>
/// The account the Gists page works for: its GitHub token and the user id its library is
/// filed under. Each read follows the account signed in now.
/// </summary>
internal sealed class GistAccountSession
{
    private const string PublicUserId = "public";

    private readonly IAuthService _authService;
    private readonly IAccountService _accountService;

    public GistAccountSession(IAuthService authService, IAccountService accountService)
    {
        _authService = authService;
        _accountService = accountService;
    }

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

    /// <summary>
    /// Reads the current token and user id. Returns false when there is no token, or when a
    /// personal token has no saved account to file the library under.
    /// </summary>
    public bool TryGet(out string accessToken, out string userId)
    {
        long accountId = ActiveAccount;
        accessToken = _authService.GetToken(accountId) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            userId = string.Empty;
            return false;
        }

        if (GitHubAuthenticationConstants.IsPublicAccessToken(accessToken))
        {
            userId = PublicUserId;
            return true;
        }

        if (accountId <= 0)
        {
            userId = string.Empty;
            return false;
        }

        userId = accountId.ToString(CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>
    /// Makes sure the token may write gists, asking the person to grant the gist scope when it
    /// can't. The public token needs no scope. Returns false when the scope is still missing.
    /// </summary>
    public async Task<bool> EnsureGistScopeAsync(string accessToken)
    {
        if (GitHubAuthenticationConstants.IsPublicAccessToken(accessToken))
        {
            return true;
        }

        try
        {
            return await _authService.EnsureScopesAsync("gist");
        }
        catch (Exception ex)
        {
            HandledFailureReporter.Report(ex, "gists-oauth-scope");
            return false;
        }
    }
}
