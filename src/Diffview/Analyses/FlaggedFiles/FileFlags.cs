using Diffview.Git;

namespace Diffview.Analyses.FlaggedFiles;

internal enum FlagKind
{
    // Changes the rules of the game: strong warning.
    Control,

    // Sensitive file: warning.
    CriticalPoint,
}

internal sealed record FileFlag(FlagKind Kind, string Category);

// The standard lists of control files and critical points (SPEC-V1.md, "Fichiers à signaler"): not configurable,
// defined only here (ARCHITECTURE.md, invariant 6) and reused by FlaggedFilesCited (T11).
// Pattern syntax, compared case-insensitively with the Git path ('/' separators); lockfiles are the exception, they
// keep the exact-case matching of their one definition in Diffview.Git.Lockfiles:
// - "name/" or "a/b/": a folder at any depth, everything below it matches;
// - "prefix*suffix" (one '*'): a file name at any depth;
// - anything else: an exact file name at any depth.
// Matching at any depth flags more than the tools read (a nested `scripts/` folder), which is the safe side:
// a flag only draws the human's attention.
internal static class FileFlags
{
    // Bytes of the new content above which a file is flagged as large (1 MiB).
    public const long LargeFileThreshold = 1_048_576;

    private const string Dependencies = "dependencies";

    private sealed record Rule(FlagKind Kind, string Category, string[] Patterns);

    // Read in order: the first matching rule gives the category.
    private static readonly Rule[] _rules =
    [
        new(FlagKind.Control, "diffview configuration", [".diffview.yml"]),
        new(FlagKind.Control, "agent instructions", ["AGENTS.md", "CLAUDE.md", ".opencode/", ".claude/"]),
        new(FlagKind.Control, "CI/CD", [
            ".github/workflows/", ".github/actions/", "action.yml", "action.yaml", ".gitlab-ci.yml", ".gitlab/", ".circleci/", "azure-pipelines.yml", "Jenkinsfile", ".travis.yml",
            "bitbucket-pipelines.yml", ".buildkite/", ".drone.yml", ".woodpecker/", ".woodpecker.yml",
            ".forgejo/workflows/", ".gitea/workflows/",
        ]),
        new(FlagKind.Control, "Git hooks", [
            ".husky/", ".githooks/", "lefthook.yml", "lefthook.yaml", ".lefthook.yml", ".lefthook.yaml",
            ".pre-commit-config.yaml",
        ]),
        new(FlagKind.Control, "secrets", [
            ".env*", "*.pem", "*.key", "*.p12", "*.pfx", "*.jks", "*.keystore", "id_rsa*", "id_ecdsa*", "id_ed25519*",
            ".netrc",
        ]),
        new(FlagKind.CriticalPoint, Dependencies, [
            "package.json", ".gitmodules", ".npmrc", ".yarnrc.yml", "deno.json", "*.csproj", "*.fsproj", "*.vbproj", "Directory.Build.props",
            "Directory.Build.targets", "Directory.Packages.props", "packages.config", "nuget.config", "global.json",
            "Cargo.toml", "go.mod", "pyproject.toml", "requirements*.txt", "Pipfile", "setup.py", "setup.cfg", "Gemfile",
            "*.gemspec", "composer.json", "pom.xml", "build.gradle", "build.gradle.kts", "settings.gradle",
            "settings.gradle.kts", "libs.versions.toml", "mix.exs", "pubspec.yaml", "Package.swift", "Podfile",
        ]),
        new(FlagKind.CriticalPoint, "containers and infrastructure", [
            "Dockerfile", "Dockerfile.*", "*.dockerfile", "Containerfile", "docker-compose*", "compose.yml", "compose.yaml",
            "infra/", "infrastructure/", "terraform/", "k8s/", "helm/", "*.tf", "*.tfvars", "*.bicep",
        ]),
        new(FlagKind.CriticalPoint, "build scripts", [
            "Makefile", "GNUmakefile", "*.mk", "scripts/", "build.sh", "build.ps1", "build.cake", "Rakefile", "justfile",
            "Taskfile.yml", "CMakeLists.txt", "*.cmake", "meson.build",
        ]),
    ];

    // Null when the file is neither a control file nor a critical point. A control file wins over a critical point,
    // and a rename is classified by both its old and its new path (moving `.env` to `notes.txt` is still flagged);
    // the new path wins between two categories of the same kind. Binary and large files are critical points
    // of their own, judged on the new content: a deleted binary is not flagged (Git still reports it as binary).
    // A submodule (no blob size although not deleted) is a dependency: moving it pulls in other code.
    public static FileFlag? Classify(ChangedFile file)
    {
        string[] paths = file.OldPath is null ? [file.Path] : [file.Path, file.OldPath];
        var byPath = paths.Select(Classify).OfType<FileFlag>().ToList();
        return byPath.FirstOrDefault(flag => flag.Kind == FlagKind.Control)
            ?? byPath.FirstOrDefault()
            ?? (file.NewBlobSize is null && file.Status != ChangeStatus.Deleted
                ? new FileFlag(FlagKind.CriticalPoint, Dependencies) : null)
            ?? (file.IsBinary && file.Status != ChangeStatus.Deleted ? new FileFlag(FlagKind.CriticalPoint, "binary") : null)
            ?? (file.NewBlobSize > LargeFileThreshold ? new FileFlag(FlagKind.CriticalPoint, "large file") : null);
    }

    private static FileFlag? Classify(string gitPath)
    {
        var rule = _rules.FirstOrDefault(rule => rule.Patterns.Any(pattern => Matches(pattern, gitPath)));
        return rule is not null ? new FileFlag(rule.Kind, rule.Category)
            : Lockfiles.IsLockfile(gitPath) ? new FileFlag(FlagKind.CriticalPoint, Dependencies)
            : null;
    }

    private static bool Matches(string pattern, string gitPath)
    {
        const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;
        if (pattern.EndsWith('/'))
        {
            return gitPath.StartsWith(pattern, IgnoreCase) || gitPath.Contains("/" + pattern, IgnoreCase);
        }
        var fileName = gitPath[(gitPath.LastIndexOf('/') + 1)..];
        var star = pattern.IndexOf('*');
        if (star < 0)
        {
            return fileName.Equals(pattern, IgnoreCase);
        }
        var (prefix, suffix) = (pattern[..star], pattern[(star + 1)..]);
        return fileName.Length >= prefix.Length + suffix.Length
            && fileName.StartsWith(prefix, IgnoreCase)
            && fileName.EndsWith(suffix, IgnoreCase);
    }
}
