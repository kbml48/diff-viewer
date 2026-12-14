using System.Text.RegularExpressions;
using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using ArchitectureModel = ArchUnitNET.Domain.Architecture;

namespace Diffview.Tests.Architecture;

// The invariants of ARCHITECTURE.md ("Invariants") that hold on the types of src/Diffview.
// Dependencies are read from the compiled code (signatures and method bodies), not from `using`;
// the compiler inlines constants and enum values, so reading one from another namespace is not seen.
// A rule about a namespace that does not exist yet passes without any type to check: it is
// written ahead so that the pull request creating the namespace is held to it.
public sealed class InvariantTests
{
    private static readonly ArchitectureModel _diffview =
        new ArchLoader().LoadAssemblies(typeof(Program).Assembly).Build();

    // A namespace and every namespace below it, as a regular expression.
    private static string AndBelow(string ns) => $@"{Regex.Escape(ns)}(\..+)?";

    private const string AnyAnalysis = @"Diffview\.Analyses\..+";

    // The whole Diffview.Server namespace is allowed because the browser-opening class does not exist
    // yet: the pull request that creates it (T20) narrows this exception to that class.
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
        var distinctViolations = violations.Distinct().ToList();

        Assert.True(distinctViolations.Count == 0,
            "ARCHITECTURE.md, invariant 4 (analyses are independent) is broken:\n"
            + string.Join('\n', distinctViolations));
    }

    // Each layer: the namespaces it covers, then the Diffview namespaces they may reference (themselves included).
    private static readonly Dictionary<string, (string Covered, string[] Allowed)> _flow = new()
    {
        ["Git"] = (AndBelow("Diffview.Git"), [AndBelow("Diffview.Git")]),
        ["Model"] = (AndBelow("Diffview.Model"), [AndBelow("Diffview.Model"), AndBelow("Diffview.Git")]),
        ["Configuration"] = (AndBelow("Diffview.Configuration"), [AndBelow("Diffview.Configuration"), AndBelow("Diffview.Git")]),
        ["Report"] = (AndBelow("Diffview.Report"), [AndBelow("Diffview.Report"), AndBelow("Diffview.Git"), AndBelow("Diffview.Configuration")]),
        ["Analyses registry"] = (@"Diffview\.Analyses", [AndBelow("Diffview.Analyses"), .. Domain]),
        ["Analysis"] = (AnyAnalysis, [AnyAnalysis, .. Domain]),
        ["Output"] = (AndBelow("Diffview.Output"), [AndBelow("Diffview.Output"), .. Domain]),
        ["Server"] = (AndBelow("Diffview.Server"), [AndBelow("Diffview.Server"), AndBelow("Diffview.Output"), @"Diffview\.Analyses", .. Domain]),
        // The CLI references everything but the analyses themselves (only through the registry).
        ["CLI"] = (@"Diffview", [@"Diffview", @"Diffview\.(?!Analyses\.).+"]),
    };

    private static string[] Domain =>
        [AndBelow("Diffview.Model"), AndBelow("Diffview.Git"), AndBelow("Diffview.Configuration"), AndBelow("Diffview.Report")];

    public static TheoryData<string> Layers => [.. _flow.Keys];

    [Theory]
    [MemberData(nameof(Layers))]
    public void Invariant5DependenciesFollowTheFlow(string layer)
    {
        var (covered, allowed) = _flow[layer];
        var forbidden = $"^(?!(?:{string.Join('|', allowed)})$)Diffview(\\..+)?$";
        var rule = Types().That().ResideInNamespaceMatching($"^(?:{covered})$")
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(forbidden)
            .WithoutRequiringPositiveResults();

        AssertHolds(rule, $"invariant 5 (dependencies follow the flow), for {layer}");
    }

    // A namespace that no layer covers would escape the rules above: a new namespace needs its row,
    // in ARCHITECTURE.md and here.
    [Fact]
    public void Invariant5CoversEveryDiffviewNamespace()
    {
        var covered = new Regex($"^(?:{string.Join('|', _flow.Values.Select(layer => layer.Covered))})$");
        var uncovered = _diffview.Namespaces.Select(ns => ns.FullName)
            .Where(ns => Regex.IsMatch(ns, @"^Diffview(\.|$)") && !covered.IsMatch(ns))
            .ToList();

        Assert.True(uncovered.Count == 0,
            "ARCHITECTURE.md, invariant 5: namespaces without a row in the flow:\n" + string.Join('\n', uncovered));
    }

    private static void AssertHolds(IArchRule rule, string invariant)
    {
        var failures = rule.Evaluate(_diffview).Where(result => !result.Passed).Select(result => result.Description).ToList();
        Assert.True(failures.Count == 0, $"ARCHITECTURE.md, {invariant} is broken:\n{string.Join('\n', failures)}");
    }
}
