using NetArchTest.Rules;

namespace ChainTrace.UnitTests;

/// <summary>
/// Enforces the Clean Architecture dependency rule at build time, so a wrong
/// reference fails CI instead of slowly eroding the layering.
/// </summary>
public class ArchitectureTests
{
    private const string DataNs = "ChainTrace.Data";
    private const string ServicesNs = "ChainTrace.Services";
    private const string ApiNs = "ChainTrace.Api";

    [Fact]
    public void Core_depends_on_no_other_layer_or_framework()
    {
        var result = Types.InAssembly(ChainTrace.Core.AssemblyReference.Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(DataNs, ServicesNs, ApiNs, "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Npgsql")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Services_do_not_touch_the_database_or_the_web_layer()
    {
        var result = Types.InAssembly(ChainTrace.Services.AssemblyReference.Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(DataNs, ApiNs, "Microsoft.EntityFrameworkCore", "Npgsql", "Microsoft.AspNetCore")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Data_does_not_depend_on_services_or_api()
    {
        var result = Types.InAssembly(ChainTrace.Data.AssemblyReference.Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(ServicesNs, ApiNs)
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    private static string Describe(TestResult result) =>
        "Violating types: " + string.Join(", ", result.FailingTypeNames ?? []);
}
