namespace Diffview.Configuration;

// `.diffview.yml` as read at the base of the review (SPEC-V1.md, "Principe 2"): one entry per contract step
// that has a command, in the contract order.
internal sealed record DiffviewConfig(int Version, IReadOnlyList<StepConfig> Steps)
{
    public const string FileName = ".diffview.yml";

    public const string CodeReview = "code-review";

    // The steps configured in .diffview.yml, in the contract order; code-review comes last and is never configured.
    public static IReadOnlyList<string> ConfigurableSteps { get; } =
        ["format", "build", "static-analysis", "test", "security-scan"];

    // Every step of the contract: what an invalid configuration requires (fail closed).
    public static IReadOnlyList<string> AllSteps { get; } = [.. ConfigurableSteps, CodeReview];

    // The steps the execution report must hold: those not skipped, then code-review.
    public IReadOnlyList<string> RequiredSteps =>
        [.. Steps.Where(step => step.SkipReason is null).Select(step => step.Name), CodeReview];
}

// Exactly one of Command and SkipReason is set.
internal sealed record StepConfig(string Name, string? Command, string? SkipReason);

// Config is null if and only if Errors is not empty. Errors are about .diffview.yml and do not repeat its name:
// a finding carries it as its path, other outputs prefix it ("<file>: <error>").
internal sealed record ConfigReadResult(DiffviewConfig? Config, IReadOnlyList<string> Errors)
{
    public IReadOnlyList<string> RequiredSteps => Config?.RequiredSteps ?? DiffviewConfig.AllSteps;
}
