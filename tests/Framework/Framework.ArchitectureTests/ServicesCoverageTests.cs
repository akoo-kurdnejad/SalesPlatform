using static Framework.ArchitectureTests.FrameworkArchitecture;

namespace Framework.ArchitectureTests;

/// <summary>
/// "The framework does not depend on any service" only sees the service assemblies it loads. This test fails as soon as
/// a project under src/Services is not part of <see cref="FrameworkArchitecture.ServiceAssemblies"/>, so a new bounded
/// context cannot silently escape the rule.
/// </summary>
public class ServicesCoverageTests
{
    [Fact]
    public void Every_project_under_src_Services_is_covered_by_the_framework_rules()
    {
        var servicesDirectory = Path.Combine(RepositoryRoot(), "src", "Services");

        var projectsOnDisk = Directory
            .EnumerateFiles(servicesDirectory, "*.csproj", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var covered = ServiceAssemblies
            .Select(a => a.GetName().Name!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.NotEmpty(projectsOnDisk);
        var missing = projectsOnDisk.Except(covered).ToList();
        Assert.True(missing.Count == 0,
            "Service projects not covered by the framework architecture rules (add a ProjectReference in " +
            "Framework.ArchitectureTests.csproj and an entry in FrameworkArchitecture.ServiceAssemblies): " +
            string.Join(", ", missing));
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SalesPlatform.slnx")))
                return directory.FullName;
        }

        throw new InvalidOperationException("SalesPlatform.slnx not found above " + AppContext.BaseDirectory);
    }
}
