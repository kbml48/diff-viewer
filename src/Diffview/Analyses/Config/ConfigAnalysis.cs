using Diffview.Configuration;
using Diffview.Model;

namespace Diffview.Analyses.Config;

// SPEC-V1.md ("Verdict"): an invalid .diffview.yml at the base, including a step still TODO, fails `check`.
// One Failure per problem, so that the human fixes them all at once.
internal sealed class ConfigAnalysis : IAnalysis
{
    public string Id => "config";

    public AnalysisResult Run(Review review) =>
        new(Id, DiffviewConfigReader.ReadAtBase(review.Repository, review.Range).Errors
            .Select(error => new Finding(Severity.Failure, error, DiffviewConfig.FileName))
            .ToList());
}
