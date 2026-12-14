using Diffview.Git;

namespace Diffview.Tests.Git;

public sealed class LockfilesTests
{
    [Theory]
    [InlineData("yarn.lock")]
    [InlineData("src/Diffview/packages.lock.json")]
    [InlineData("crates/core/Cargo.lock")]
    [InlineData("go.sum")]
    public void StandardLockfileNamesAreLockfilesInAnyFolder(string path) => Assert.True(Lockfiles.IsLockfile(path));

    [Theory]
    [InlineData("package.json")]
    [InlineData("my-yarn.lock")]
    [InlineData("yarn.lock/readme.md")]
    [InlineData("cargo.lock")]
    public void OtherNamesAreNotLockfiles(string path) => Assert.False(Lockfiles.IsLockfile(path));
}
