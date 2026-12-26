using System.Reflection;
using NetArchTest.Rules;

namespace MarketFlow.ArchitectureTests;

public class DependencyRuleTests
{
    private const string Api = "MarketFlow.Api";
    private const string Application = "MarketFlow.Application";
    private const string Domain = "MarketFlow.Domain";
    private const string Infrastructure = "MarketFlow.Infrastructure";

    private static readonly Assembly ApiAssembly = Assembly.Load(Api);
    private static readonly Assembly ApplicationAssembly = Assembly.Load(Application);
    private static readonly Assembly DomainAssembly = Assembly.Load(Domain);

    [Fact]
    public void Domain_should_not_depend_on_outer_layers_or_infrastructure()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                Api,
                Application,
                Infrastructure,
                "Microsoft.EntityFrameworkCore",
                "Npgsql",
                // IdentityUser (Models/User) is the one allowed ASP.NET dependency in Domain.
                "Microsoft.AspNetCore.Mvc")
            .GetResult();

        Assert.True(result.IsSuccessful,
            "Domain must be dependency-free:\n" + string.Join("\n", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Application_should_not_depend_on_outer_layers_or_persistence()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                Api,
                Infrastructure,
                "Microsoft.EntityFrameworkCore",
                "Npgsql",
                "Microsoft.AspNetCore")
            .GetResult();

        Assert.True(result.IsSuccessful,
            "Application must not see EF Core, Npgsql or ASP.NET Core:\n" +
            string.Join("\n", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Api_controllers_should_not_reference_EF_Core_types_directly()
    {
        var result = Types.InAssembly(ApiAssembly)
            .That().ResideInNamespace("MarketFlow.Api.Controllers")
            .ShouldNot()
            .HaveDependencyOnAny(Infrastructure, "Microsoft.EntityFrameworkCore")
            .GetResult();

        Assert.True(result.IsSuccessful,
            "Controllers must talk to Application, not EF Core:\n" +
            string.Join("\n", result.FailingTypeNames ?? []));
    }
}
