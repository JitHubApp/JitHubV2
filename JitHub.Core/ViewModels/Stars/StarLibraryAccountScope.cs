using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.Accounts;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.GitHub.Transport;

namespace JitHub.Core.ViewModels.Stars;

/// <summary>
/// The account the Stars page works for: its GitHub token and the library
/// partition its stars live in. Each refresh follows the account signed in now.
/// </summary>
internal sealed class StarLibraryAccountScope
{
    private const string PublicPartition = "public";
    private const string UnknownPartition = "current";

    private readonly IAuthService _authService;
    private readonly IAccountService _accountService;

    public StarLibraryAccountScope(IAuthService authService, IAccountService accountService)
    {
        _authService = authService;
        _accountService = accountService;
    }

    public string AccessToken { get; private set; } = string.Empty;

    public string UserId { get; private set; } = UnknownPartition;

    /// <summary>True when there is a token and a known partition to file work under.</summary>
    public bool CanRunAccountWork =>
        !string.IsNullOrWhiteSpace(AccessToken) &&
        !string.Equals(UserId, UnknownPartition, StringComparison.OrdinalIgnoreCase);

    private long ActiveUser => _authService.AuthenticatedUser?.Id ?? _accountService.GetUser();

    /// <summary>Loads the token for the first time; returns false when there is none.</summary>
    public async Task<bool> TryLoadAsync(CancellationToken cancellationToken)
    {
        AccessToken = await _authService.GetValidTokenAsync(ActiveUser, cancellationToken) ?? string.Empty;
        UserId = GetPartition(AccessToken);
        return !string.IsNullOrWhiteSpace(AccessToken);
    }

    /// <summary>Reloads the token before account work, and throws when there is none.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        string? token = await _authService.GetValidTokenAsync(ActiveUser, cancellationToken);
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new GitHubAuthenticationException("GitHub authentication is unavailable.");
        }

        AccessToken = token;
        UserId = GetPartition(token);
    }

    public bool Owns(string userId) =>
        string.Equals(userId, UserId, StringComparison.Ordinal);

    // The account is read again after the token arrives, so a sign-in change
    // during the wait files the work under the account signed in now.
    private string GetPartition(string token)
    {
        if (GitHubAuthenticationConstants.IsPublicAccessToken(token))
        {
            return PublicPartition;
        }

        long userId = ActiveUser;
        return userId > 0 ? userId.ToString(CultureInfo.InvariantCulture) : UnknownPartition;
    }
}
