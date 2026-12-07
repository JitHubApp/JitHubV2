using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Notifications;

namespace JitHub.Core.Tests.TestSupport.Notifications;

/// <summary>One notification page that the code under test asked for.</summary>
internal sealed record NotificationPageRequest(
    string AccessToken,
    string UserId,
    NotificationListFilter Filter,
    int Page,
    int PageSize,
    QueryFetchPolicy FetchPolicy);
