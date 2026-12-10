using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.GitHub.Transport;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>An auth service whose signed-in user and tokens come from the test.</summary>
internal sealed class ScriptedAuthService : IAuthService
{
    private readonly object _gate = new();
    private readonly List<long> _tokenRequests = [];

    public bool Authenticated { get; set; } = true;

    public GitHubUser? AuthenticatedUser { get; set; } = new() { Id = 42, Login = "viewer" };

    /// <summary>Gets or sets the user a refresh returns. Null means <see cref="AuthenticatedUser"/>.</summary>
    public GitHubUser? RefreshedUser { get; set; }

    public AuthSessionRecoveryState RecoveryState { get; set; }

    /// <summary>Gets or sets the work a sign-in runs, so a test can make it fail or be cancelled.</summary>
    public Func<Task> SignIn { get; set; } = static () => Task.CompletedTask;

    public int SignInCount { get; private set; }

    public int SignOutCount { get; private set; }

    /// <summary>Gets the authentication failures reported to this service, oldest first.</summary>
    public List<GitHubAuthenticationException> AuthenticationFailures { get; } = [];

    /// <summary>Gets or sets the token for each user. A blank or null token means no token.</summary>
    public Func<long, string?> Token { get; set; } = static _ => "token";

    /// <summary>Gets or sets work that runs before each valid-token request, so a test can block or fail it.</summary>
    public Func<CancellationToken, Task> BeforeValidToken { get; set; } = static _ => Task.CompletedTask;

    /// <summary>Gets the users whose valid token was requested, oldest first.</summary>
    public IReadOnlyList<long> TokenRequests
    {
        get
        {
            lock (_gate)
            {
                return _tokenRequests.ToArray();
            }
        }
    }

    public void ClearTokenRequests()
    {
        lock (_gate)
        {
            _tokenRequests.Clear();
        }
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task Authenticate()
    {
        SignInCount++;
        return SignIn();
    }

    /// <summary>Gets or sets the answer to a scope request, so a test can refuse or fail it.</summary>
    public Func<string[], Task<bool>> EnsureScopes { get; set; } = static _ => Task.FromResult(true);

    /// <summary>Gets the scopes of each scope request, oldest first.</summary>
    public List<string[]> ScopeRequests { get; } = [];

    public Task<bool> EnsureScopesAsync(params string[] scopes)
    {
        ScopeRequests.Add(scopes);
        return EnsureScopes(scopes);
    }

    public Task<GitHubUser?> RefreshAuthenticatedUserAsync() => Task.FromResult(RefreshedUser ?? AuthenticatedUser);

    public string? GetToken(long userId) => Token(userId);

    public async Task<string?> GetValidTokenAsync(long userId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _tokenRequests.Add(userId);
        }

        await BeforeValidToken(cancellationToken);
        return Token(userId);
    }

    public bool CheckAuth(long userId) => true;

    public void SignOut() => SignOutCount++;

    public bool HandleAuthenticationFailure(GitHubAuthenticationException exception)
    {
        AuthenticationFailures.Add(exception);
        return true;
    }
}
