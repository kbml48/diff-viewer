namespace Diffview;

// The only place where diffview exit codes are defined (SPEC-V1.md, "Interface CLI").
internal static class ExitCodes
{
    public const int Success = 0;

    // `diffview check`: the branch is not ready for review.
    public const int CheckFailed = 1;

    // Invalid command line, or an environment diffview cannot work in (no Git repository, missing tool…).
    public const int UsageError = 2;
}
