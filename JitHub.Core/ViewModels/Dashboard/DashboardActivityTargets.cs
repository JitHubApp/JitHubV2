using System;
using System.Diagnostics.CodeAnalysis;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.ViewModels.Activities;

namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>Finds the repository an activity link opens.</summary>
internal static class DashboardActivityTargets
{
    /// <summary>
    /// Gets the target's repository, or builds one from its full name. Returns false
    /// when there is no target, it is not supported yet, or it names no repository.
    /// </summary>
    public static bool TryGetRepository(
        [NotNullWhen(true)] ActivityNavigationTarget? target,
        [NotNullWhen(true)] out GitHubRepository? repository)
    {
        if (target is null
            || target.Kind == ActivityNavigationTargetKind.UnsupportedTodo
            || string.IsNullOrWhiteSpace(target.RepositoryFullName))
        {
            repository = null;
            return false;
        }

        repository = CreateRepository(target);
        return true;
    }

    private static GitHubRepository CreateRepository(ActivityNavigationTarget target)
    {
        if (target.Repository is { FullName: { Length: > 0 } } repository)
        {
            return repository;
        }

        string[] parts = target.RepositoryFullName.Split('/', 2, StringSplitOptions.TrimEntries);
        string owner = parts.Length == 2 ? parts[0] : string.Empty;
        string name = parts.Length == 2 ? parts[1] : target.RepositoryFullName;

        return new GitHubRepository
        {
            Name = name,
            FullName = target.RepositoryFullName,
            HtmlUrl = $"https://github.com/{target.RepositoryFullName}",
            Owner = new GitHubRepositoryOwner
            {
                Login = owner,
                HtmlUrl = string.IsNullOrWhiteSpace(owner) ? null : $"https://github.com/{owner}"
            }
        };
    }
}
