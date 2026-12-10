namespace JitHub.Git.Discovery.Internal;

/// <summary>A place Git might be installed.</summary>
internal sealed record GitCandidate(string ExecutablePath, GitInstallationSource Source);
