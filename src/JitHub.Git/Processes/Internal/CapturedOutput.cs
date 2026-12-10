namespace JitHub.Git.Processes.Internal;

/// <summary>The bytes collected from one output stream, up to its limit.</summary>
/// <param name="Bytes">The collected bytes.</param>
/// <param name="Truncated">Whether the stream had more bytes than the limit.</param>
internal readonly record struct CapturedOutput(byte[] Bytes, bool Truncated);
