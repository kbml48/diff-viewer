using Diffview.Configuration;
using Diffview.Model;
using Diffview.Report;

namespace Diffview.Analyses.Contract;

// SPEC-V1.md ("Vérification de présence par diffview"): the execution report of the tip must exist, match the
// schema, be about the tip and list every required step. The steps' content is never analysed.
internal sealed class ContractAnalysis : IAnalysis
{
    private const string NotMet = "contract not met";

    public string Id => "contract";

    public AnalysisResult Run(Review review)
    {
        var config = DiffviewConfigReader.ReadAtBase(review.Repository, review.Range);
        var read = ExecutionReportReader.ReadForTip(review.Repository, review.Range);
        var reportPath = ExecutionReport.RelativePath(review.Range.BranchSha);
        var findings = new List<Finding>();
        var report = read.Report;
        if (read.Error is not null)
        {
            findings.Add(Failure($"the execution report {reportPath} {read.Error}"));
        }
        else if (report is null)
        {
            findings.Add(Failure($"no execution report for the tip {review.Range.BranchSha}: write <git-common-dir>/{reportPath}"));
        }
        else if (report.Sha != review.Range.BranchSha)
        {
            findings.Add(Failure($"the execution report {reportPath} is about {report.Sha}, not the tip {review.Range.BranchSha}"));
            report = null;
        }

        var steps = DiffviewConfig.AllSteps.Select(name => Step(name, config, report)).ToList();
        findings.AddRange(steps
            .Where(step => step.Status == ContractStepStatus.Missing && report is not null)
            .Select(step => Failure($"step '{step.Name}' is missing from the execution report")));
        return new(Id, findings, new ContractDetails(read.Report is not null || read.Error is not null, report?.Agent, steps));
    }

    // A step skipped by a valid configuration stays skipped even if the report lists it: the base decides.
    private static ContractStep Step(string name, ConfigReadResult config, ExecutionReport? report)
    {
        if (!config.RequiredSteps.Contains(name))
        {
            // Only a valid configuration skips a step.
            var skipReason = config.Config!.Steps.First(step => step.Name == name).SkipReason;
            return new(name, ContractStepStatus.Skip, skipReason, null, null, null, null);
        }
        var reported = report?.Steps.FirstOrDefault(step => step.Name == name);
        return reported is null
            ? new(name, ContractStepStatus.Missing, null, null, null, null, null)
            : new(name, ContractStepStatus.Ok, null, reported.Command, reported.DurationMs, reported.Log, reported.Summary);
    }

    // No Finding.Path, which is a Git path: the report lives in the Git common directory, not in the repository.
    private static Finding Failure(string cause) => new(Severity.Failure, $"{NotMet}: {cause}");
}

// For the contract view (T28): whether a report file exists for the tip, its agent when it is valid, and every
// contract step in the contract order.
internal sealed record ContractDetails(bool ReportPresent, string? Agent, IReadOnlyList<ContractStep> Steps);

// SkipReason is set only for Skip; the informative fields of the report only for Ok, when the report has them.
internal sealed record ContractStep(
    string Name,
    ContractStepStatus Status,
    string? SkipReason,
    string? Command,
    decimal? DurationMs,
    string? Log,
    string? Summary);

internal enum ContractStepStatus
{
    Ok,
    Missing,
    Skip,
}
