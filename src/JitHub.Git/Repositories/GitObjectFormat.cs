namespace JitHub.Git.Repositories;

/// <summary>How a repository names its objects.</summary>
public enum GitObjectFormat
{
    /// <summary>SHA-1, with 40-character object IDs.</summary>
    Sha1,

    /// <summary>SHA-256, with 64-character object IDs.</summary>
    Sha256,
}
