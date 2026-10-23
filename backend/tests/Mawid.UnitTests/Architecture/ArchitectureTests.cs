using System.Reflection;

namespace Mawid.UnitTests.Architecture;

public sealed class ArchitectureTests
{
    private static readonly Assembly Domain = Assembly.Load("Mawid.Domain");
    private static readonly Assembly Application = Assembly.Load("Mawid.Application");
    private static readonly Assembly Infrastructure = Assembly.Load("Mawid.Infrastructure");

    private static IEnumerable<string> References(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!);

    private static bool IsBcl(string name) =>
        name is "mscorlib" or "netstandard" || name.StartsWith("System", StringComparison.Ordinal);

    [Fact]
    public void Domain_references_only_NodaTime_and_the_BCL()
    {
        var offenders = References(Domain).Where(n => n != "NodaTime" && !IsBcl(n)).ToList();

        offenders.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("Microsoft.AspNetCore")]
    [InlineData("Mawid.Infrastructure")]
    [InlineData("Mawid.Api")]
    public void Application_does_not_reference_forbidden_assemblies(string prefix)
    {
        References(Application).Where(n => n.StartsWith(prefix, StringComparison.Ordinal)).ShouldBeEmpty();
    }

    [Fact]
    public void Application_references_only_Domain_FluentValidation_and_extension_abstractions()
    {
        var offenders = References(Application)
            .Where(n => n is not ("Mawid.Domain" or "NodaTime" or "FluentValidation")
                        && !IsBcl(n)
                        && !n.StartsWith("Microsoft.Extensions", StringComparison.Ordinal))
            .ToList();

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void Infrastructure_does_not_reference_Api()
    {
        References(Infrastructure).ShouldNotContain("Mawid.Api");
    }
}
