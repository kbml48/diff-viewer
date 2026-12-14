using System.Text.RegularExpressions;
using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using ArchitectureModel = ArchUnitNET.Domain.Architecture;

namespace Diffview.Tests.Architecture;

// The invariants of ARCHITECTURE.md ("Invariants") that hold on the types of src/Diffview.
// Dependencies are read from the compiled code (signatures and method bodies), not from `using`;
// the compiler inlines constants, so reading a `const` of another namespace is not seen.
// A rule about a namespace that does not exist yet passes without any type to check: it is
// written ahead so that the pull request creating the namespace is held to it.
public sealed class InvariantTests
{
    private static readonly ArchitectureModel _diffview =
        new ArchLoader().LoadAssemblies(typeof(Program).Assembly).Build();

    // A namespace and every namespace below it, as a regular expression.
    private static string AndBelow(string ns) => $@"{Regex.Escape(ns)}(\..+)?";

    private const string AnyAnalysis = @"Diffview\.Analyses\..+";

    [Fact]
    public void Invariant1OnlyGitStartsProcessesExceptTheBrowserOpeningInServer()
    {
        var rule = Types().That().DoNotResideInNamespaceMatching($"^({AndBelow("Diffview.Git")}|{AndBelow("Diffview.Server")})$")
            .Should().NotDependOnAnyTypesThat().HaveFullName("System.Diagnostics.Process")
            .AndShould().NotDependOnAnyTypesThat().HaveFullName("System.Diagnostics.ProcessStartInfo");

        AssertHolds(rule, "invariant 1 (only Diffview.Git starts processes; Diffview.Server only to open the browser)");
    }

    // Allowed references between analysis namespaces (Diffview.Analyses.<Name>), named in invariant 4.
    private static readonly HashSet<(string From, string To)> _analysisExceptions =
    [
        ("Split", "Volume"),
        ("FlaggedFilesCited", "FlaggedFiles"),
    ];

    [Fact]
    public void Invariant4AnalysesDoNotReferenceEachOtherExceptTheNamedExceptions()
    {
        var analysisName = new Regex(@"^Diffview\.Analyses\.([^.]+)");
        var violations =
            from type in _diffview.Types
            let source = analysisName.Match(type.Namespace.FullName)
            where source.Success
            from dependency in type.Dependencies
            let target = analysisName.Match(dependency.Target.Namespace.FullName)
            where target.Success && target.Groups[1].Value != source.Groups[1].Value
                && !_analysisExceptions.Contains((source.Groups[1].Value, target.Groups[1].Value))
            select $"{type.FullName} -> {dependency.Target.FullName}";

        Assert.True(!violations.Any(),
            "ARCHITECTURE.md, invariant 4 (analyses are independent) is broken:\n"
            + string.Join('\n', violations.Distinct()));
    }

    // Each row: the namespaces checked, then the Diffview namespaces they may reference (themselves included).
    public static TheoryData<string, string[]> AllowedDependencies => new()
    {
        { AndBelow("Diffview.Git"), [AndBelow("Diffview.Git")] },
        { AndBelow("Diffview.Model"), [AndBelow("Diffview.Model"), AndBelow("Diffview.Git")] },
        { AndBelow("Diffview.Configuration"), [AndBelow("Diffview.Configuration"), AndBelow("Diffview.Git")] },
        { AndBelow("Diffview.Report"), [AndBelow("Diffview.Report"), AndBelow("Diffview.Git"), AndBelow("Diffview.Configuration")] },
        { @"Diffview\.Analyses", [AndBelow("Diffview.Analyses"), .. Domain] },
        { AnyAnalysis, [AnyAnalysis, .. Domain] },
        { AndBelow("Diffview.Output"), [AndBelow("Diffview.Output"), .. Domain] },
        { AndBelow("Diffview.Server"), [AndBelow("Diffview.Server"), AndBelow("Diffview.Output"), @"Diffview\.Analyses", .. Domain] },
        // The CLI references everything but the analyses themselves (only through the registry).
        { @"Diffview", [@"Diffview", @"Diffview\.(?!Analyses\.).+"] },
    };

    private static string[] Domain =>
        [AndBelow("Diffview.Model"), AndBelow("Diffview.Git"), AndBelow("Diffview.Configuration"), AndBelow("Diffview.Report")];

    [Theory]
    [MemberData(nameof(AllowedDependencies))]
    public void Invariant5DependenciesFollowTheFlow(string checkedNamespaces, string[] allowedNamespaces)
    {
        var forbidden = $"^(?!(?:{string.Join('|', allowedNamespaces)})$)Diffview(\\..+)?$";
        var rule = Types().That().ResideInNamespaceMatching($"^(?:{checkedNamespaces})$")
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(forbidden)
            .WithoutRequiringPositiveResults();

        AssertHolds(rule, $"invariant 5 (dependencies follow the flow), for {checkedNamespaces}");
    }

    private static void AssertHolds(IArchRule rule, string invariant)
    {
        var failures = rule.Evaluate(_diffview).Where(result => !result.Passed).Select(result => result.Description);
        Assert.True(!failures.Any(), $"ARCHITECTURE.md, {invariant} is broken:\n{string.Join('\n', failures)}");
    }
}
