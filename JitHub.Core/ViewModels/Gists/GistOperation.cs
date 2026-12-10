namespace JitHub.Core.ViewModels.Gists;

/// <summary>
/// The kinds of Gists page work where a new request replaces the one before it. Stopping the
/// page cancels them in this order.
/// </summary>
internal enum GistOperation
{
    Search,
    Detail,
    FullFile,
    Mutation,
    Synchronization
}
