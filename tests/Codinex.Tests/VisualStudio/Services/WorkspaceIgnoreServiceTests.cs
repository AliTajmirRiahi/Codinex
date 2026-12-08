using System.IO;
using System.IO.Abstractions;
using Codinex.Storage.Interfaces;
using Codinex.Storage.Models;
using Codinex.VisualStudio.Services;
using FluentAssertions;
using NSubstitute;
using NUnit.Framework;

namespace Codinex.Tests.VisualStudio.Services;

[TestFixture]
public sealed class WorkspaceIgnoreServiceTests
{
    private WorkspaceIgnoreService _sut = null!;

    [SetUp]
    public void SetUp()
    {
        var settingsManager = Substitute.For<IWorkspaceSettingsManager>();
        settingsManager.Settings.Returns(new WorkspaceSettings());

        _sut = new WorkspaceIgnoreService(new FileSystem(), settingsManager);
    }

    [Test]
    public void ShouldIgnore_ShouldIgnorePathWithInvalidDirectoryCharacters()
    {
        var filePath = Path.Combine(Path.GetTempPath(), "Project") +
            "<Invalid>" + Path.DirectorySeparatorChar + "Program.cs";

        var ignored = _sut.ShouldIgnore(filePath);

        ignored.Should().BeTrue();
    }

    [Test]
    public void ShouldIgnore_ShouldNotIgnoreValidSourceFilePath()
    {
        var filePath = Path.Combine(Path.GetTempPath(), "CodinexProject", "Program.cs");

        var ignored = _sut.ShouldIgnore(filePath);

        ignored.Should().BeFalse();
    }

    [Test]
    public void ShouldIgnore_ShouldIgnoreFilesInsideDefaultIgnoredDirectories()
    {
        var filePath = Path.Combine(Path.GetTempPath(), "CodinexProject", "bin", "Program.cs");

        var ignored = _sut.ShouldIgnore(filePath);

        ignored.Should().BeTrue();
    }
}
