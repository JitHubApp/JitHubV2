using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.Accounts;
using JitHub.Core.Services.Authentication;

namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>
/// The account Home works for: its GitHub token and the partition its data is filed
/// under. Each read follows the account signed in now.
/// </summary>
internal sealed class DashboardAccountSession
{
    private const string PublicPartition = "public";
    private const string UnknownPartition = "current";

    private readonly IAuthService _authService;
    private readonly IAccountService _accountService;

    public DashboardAccountSession(IAuthService authService, IAccountService accountService)
    {
        _authService = authService;
        _accountService = accountService;
    }

    /// <summary>The saved token, or null when there is none.</summary>
    public string? Token => _authService.GetToken(ActiveAccount);

    private long ActiveAccount => _authService.AuthenticatedUser?.Id ?? _accountService.GetUser();

    /// <summary>Gets the token, renewing it first when it is about to expire.</summary>
    public Task<string?> GetValidTokenAsync(CancellationToken cancellationToken = default) =>
        _authService.GetValidTokenAsync(ActiveAccount, cancellationToken);

    /// <summary>"public" for the public token, otherwise the account id, or "current" when it is unknown.</summary>
    public string Partition(string token)
    {
        if (GitHubAuthenticationConstants.IsPublicAccessToken(token))
        {
            return PublicPartition;
        }

        long userId = ActiveAccount;
        return userId > 0 ? userId.ToString(CultureInfo.InvariantCulture) : UnknownPartition;
    }
}
