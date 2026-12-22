namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// What a step of a change of a file key did (<see cref="FileKeyRotation"/>).
/// </summary>
/// <param name="Completed">Whether the previous key is gone.</param>
/// <param name="Rewritten">How many files and archives were written again with the new key.</param>
/// <param name="Failures">What keeps the previous key: every file that does not read or is still being written.</param>
public sealed record FileKeyRotationReport(bool Completed, int Rewritten, IReadOnlyList<string> Failures);
