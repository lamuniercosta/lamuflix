using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using LamuFlix.Api.ExceptionHandling;
using LamuFlix.ArchitectureTests.Fixtures.Pipeline;
using LamuFlix.ArchitectureTests.Fixtures.Valid;
using LamuFlix.ArchitectureTests.Fixtures.Valid.Features.MediaLibrary;
using LamuFlix.ArchitectureTests.Fixtures.Valid.Ports;
using LamuFlix.ArchitectureTests.Fixtures.Violating;
using LamuFlix.ArchitectureTests.Fixtures.Violating.Features.MediaLibrary;
using LamuFlix.Core;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Pipeline;
using LamuFlix.ServiceDefaults;
using NetArchTest.Rules;
using Xunit;
using ArchitectureResult = NetArchTest.Rules.TestResult;

namespace LamuFlix.ArchitectureTests;

public sealed class ArchitectureTests
{
    private static readonly Assembly Core = CoreAssembly.Instance;

    private static readonly Assembly Fixtures = typeof(SealedCommandFixture).Assembly;

    private const string PortWhitelistPattern =
        "^(IMovieRepository|IMovieCatalog|IMetadataProvider|IEnrichmentQueue|IMediaLibraryScanner|ILibraryFolderDiscovery|IMovieFolderImporter|IMediaPlayerLauncher|IRecommendationCandidateSource|IRecommendationProfileSource|IRecommendationRowsVersionSource|IPlaybackHistory|IMovieFeaturesRepository|IEnrichmentOutbox|IEnrichmentStatusNotifier|IOmdbRequestGate|IThumbnailGenerator|ILibraryFileReader|ISubtitleProvider|ISubtitleSidecarStore|IStreamConversionService|ISubtitleDownloadRecordStore|ISubtitleTimingService)$";

    private const string HelperNamespacePattern =
        @"(^|[.])(Util|Utils|Utility|Common|Helper|Helpers|Misc)([.]|$)";

    private const string ProductionPersistenceRoot = "LamuFlix.Infrastructure.Persistence";

    private const string FixturePersistenceRoot =
        "LamuFlix.ArchitectureTests.Fixtures.Valid.Infrastructure.Persistence";

    private static readonly string[] EfDependencyNames =
    [
        "Microsoft.EntityFrameworkCore",
        "Npgsql.EntityFrameworkCore",
    ];

    private static readonly string[] ProductionEfExceptions =
    [
        "LamuFlix.Infrastructure.Enrichment.OutboxRelayHostedService",
        "Program",
    ];

    private static readonly string[] FixtureEfExceptions =
    [
        "LamuFlix.ArchitectureTests.Fixtures.Valid.Enrichment.OutboxRelayHostedService",
        "LamuFlix.ArchitectureTests.Fixtures.Valid.Program",
    ];

    [Fact]
    public void Core_must_not_reference_entity_framework_core()
    {
        _ = CoreAssembly.Logger;
        _ = CoreAssembly.Categories;
        AssertNoDependency(Core, "Microsoft.EntityFrameworkCore");
        AssertNoDependency(Core, "EntityFrameworkCore");
    }

    [Fact]
    public void Production_applications_must_not_use_helper_namespace_segments()
    {
        var violations = ProductionApplicationAssemblies()
            .SelectMany(FindHelperNamespaceViolations)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Helper_namespace_rule_accepts_partial_names_and_rejects_exact_segments()
    {
        var violations = FindHelperNamespaceViolations(Fixtures);
        string[] exactSegments =
        [
            "LamuFlix.ArchitectureTests.Fixtures.Violating.HelperNamespaces.Util.UtilFixture",
            "LamuFlix.ArchitectureTests.Fixtures.Violating.HelperNamespaces.Utils.UtilsFixture",
            "LamuFlix.ArchitectureTests.Fixtures.Violating.HelperNamespaces.Utility.UtilityFixture",
            "LamuFlix.ArchitectureTests.Fixtures.Violating.HelperNamespaces.Common.CommonFixture",
            "LamuFlix.ArchitectureTests.Fixtures.Violating.HelperNamespaces.Helper.HelperFixture",
            "LamuFlix.ArchitectureTests.Fixtures.Violating.HelperNamespaces.Helpers.HelpersFixture",
            "LamuFlix.ArchitectureTests.Fixtures.Violating.HelperNamespaces.Misc.MiscFixture",
        ];
        string[] partialNames =
        [
            "LamuFlix.ArchitectureTests.Fixtures.Valid.PartialNamespaces.Utilities.UtilitiesFixture",
            "LamuFlix.ArchitectureTests.Fixtures.Valid.PartialNamespaces.UtilsSuffix.UtilsSuffixFixture",
            "LamuFlix.ArchitectureTests.Fixtures.Valid.PartialNamespaces.UtilityFactory.UtilityFactoryFixture",
            "LamuFlix.ArchitectureTests.Fixtures.Valid.PartialNamespaces.Commonality.CommonalityFixture",
            "LamuFlix.ArchitectureTests.Fixtures.Valid.PartialNamespaces.HelperMethods.HelperMethodsFixture",
            "LamuFlix.ArchitectureTests.Fixtures.Valid.PartialNamespaces.HelpersRegistry.HelpersRegistryFixture",
            "LamuFlix.ArchitectureTests.Fixtures.Valid.PartialNamespaces.Miscellany.MiscellanyFixture",
        ];

        Assert.All(exactSegments, name => Assert.Contains(name, violations));
        Assert.All(partialNames, name => Assert.DoesNotContain(name, violations));
    }

    [Fact]
    public void Ef_core_dependencies_must_stay_in_persistence_or_exact_allowed_types()
    {
        Assert.NotNull(typeof(GlobalExceptionHandler).Assembly.GetType("Program", throwOnError: false));
        Assert.NotNull(typeof(MovieLibraryPathMigrationGate).Assembly.GetType(
            "LamuFlix.Infrastructure.Enrichment.OutboxRelayHostedService",
            throwOnError: false));

        var violations = ProductionApplicationAssemblies()
            .SelectMany(assembly => FindEfPlacementViolations(
                assembly,
                ProductionPersistenceRoot,
                ProductionEfExceptions))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Ef_placement_rule_accepts_persistence_and_exact_exceptions_only()
    {
        var violations = FindEfPlacementViolations(Fixtures, FixturePersistenceRoot, FixtureEfExceptions);
        var withProductionExceptions = FindEfPlacementViolations(
            Fixtures,
            FixturePersistenceRoot,
            ProductionEfExceptions);

        Assert.DoesNotContain(
            "LamuFlix.ArchitectureTests.Fixtures.Valid.Infrastructure.Persistence.EfInsidePersistenceFixture",
            violations);
        Assert.All(FixtureEfExceptions, name => Assert.DoesNotContain(name, violations));
        Assert.Contains(
            "LamuFlix.ArchitectureTests.Fixtures.Violating.EfOutsidePersistenceMethodBodyFixture",
            violations);
        Assert.Contains(
            "LamuFlix.ArchitectureTests.Fixtures.Violating.EfNearMatchOutsidePersistenceFixture",
            violations);
        Assert.All(FixtureEfExceptions, name => Assert.Contains(name, withProductionExceptions));
    }

    [Fact]
    public void Core_must_not_reference_npgsql()
    {
        AssertNoDependency(Core, "Npgsql");
    }

    [Fact]
    public void Core_must_not_reference_rabbitmq()
    {
        AssertActivitySourceNamesStayInCore();
        AssertNoAssemblyReference(Core, "RabbitMQ");
        AssertNoDependencyExcept(Core, "RabbitMQ", nameof(TelemetryConstants));
    }

    [Fact]
    public void Core_must_not_reference_infrastructure()
    {
        AssertNoDependency(Core, "LamuFlix.Infrastructure");
    }

    [Fact]
    public void Core_must_not_reference_fluentvalidation_dependency_injection_or_opentelemetry()
    {
        AssertNoDependency(Core, "FluentValidation");
        AssertNoDependency(Core, "Microsoft.Extensions.DependencyInjection");
        AssertNoDependency(Core, "OpenTelemetry");
    }

    [Fact]
    public void Core_commands_must_be_sealed()
    {
        AssertSealed(Core, "Command", nameof(SealedCommandFixture), nameof(UnsealedCommandFixture));
    }

    [Fact]
    public void Core_queries_must_be_sealed()
    {
        AssertSealed(Core, "Query", nameof(SealedQueryFixture), nameof(UnsealedQueryFixture));
    }

    [Fact]
    public void Core_handlers_must_be_sealed()
    {
        AssertSealed(Core, "Handler", nameof(SealedHandlerFixture), nameof(UnsealedHandlerFixture));
    }

    [Fact]
    public void Core_features_must_depend_only_on_ports_domain_or_pipeline()
    {
        var coreViolations = FindPortViolations(
            Core,
            "LamuFlix.Core.Features",
            "LamuFlix.Core.Ports",
            "LamuFlix.Core.Domain",
            "LamuFlix.Core.Pipeline");
        Assert.True(coreViolations.Count == 0, string.Join(", ", coreViolations));

        var valid = FindPortViolations(
            Fixtures,
            "LamuFlix.ArchitectureTests.Fixtures.Valid.Features",
            "LamuFlix.ArchitectureTests.Fixtures.Valid.Ports",
            "LamuFlix.ArchitectureTests.Fixtures.Valid.Domain",
            "LamuFlix.ArchitectureTests.Fixtures.Valid.Pipeline");
        Assert.True(valid.Count == 0, string.Join(", ", valid));
        _ = new PortMediatedFixture(new StubMediaPort()).Port.Title;
        _ = new DirectFeatureCouplingFixture().User.Name;

        var violating = FindPortViolations(
            Fixtures,
            "LamuFlix.ArchitectureTests.Fixtures.Violating.Features",
            "LamuFlix.ArchitectureTests.Fixtures.Violating.Ports",
            "LamuFlix.ArchitectureTests.Fixtures.Violating.Domain",
            "LamuFlix.ArchitectureTests.Fixtures.Violating.Pipeline");
        Assert.Contains(nameof(DirectFeatureCouplingFixture), string.Join(", ", violating));
    }

    [Fact]
    public void Closed_handlers_must_be_sealed_and_requests_must_be_sealed_records()
    {
        AssertNoHandlerShapeViolations(Core);
        AssertNoHandlerShapeViolations(typeof(TracingDecorator<,>).Assembly);
        AssertNoHandlerShapeViolations(typeof(GlobalExceptionHandler).Assembly);

        var violations = FindHandlerShapeViolations(typeof(SealedRecordRequestCommandHandler).Assembly);
        Assert.Contains(
            violations,
            violation => violation.HandlerName == nameof(UnsealedRequestCommandHandler)
                && violation.Reason == "request is not sealed");
        Assert.Contains(
            violations,
            violation => violation.HandlerName == nameof(SealedNonRecordRequestCommandHandler)
                && violation.Reason == "request is not a record");
        Assert.DoesNotContain(
            violations,
            violation => violation.HandlerName == nameof(SealedNonRecordRequestCommandHandler)
                && violation.Reason == "request is not sealed");
        Assert.Contains(
            violations,
            violation => violation.HandlerName == nameof(UnsealedPipelineCommandHandler)
                && violation.Reason == "handler is not sealed");
        Assert.DoesNotContain(
            violations,
            violation => violation.HandlerName == nameof(SealedRecordRequestCommandHandler));
        Assert.Contains(
            violations,
            violation => violation.HandlerName == nameof(UnsealedRequestQueryHandler)
                && violation.Reason == "request is not sealed");
        Assert.DoesNotContain(
            violations,
            violation => violation.HandlerName == nameof(SealedRecordRequestQueryHandler));
    }

    [Fact]
    public void Core_ports_must_match_the_constitution_whitelist()
    {
        var ports = Types.InAssembly(Core)
            .That()
            .ResideInNamespace("LamuFlix.Core.Ports")
            .And()
            .AreInterfaces()
            .GetTypes()
            .ToList();

        Assert.True(ports.Count >= 6, $"Expected at least 6 ports, found {ports.Count}.");

        var result = Types.InAssembly(Core)
            .That()
            .ResideInNamespace("LamuFlix.Core.Ports")
            .And()
            .AreInterfaces()
            .Should()
            .HaveNameMatching(PortWhitelistPattern)
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Core_must_not_reference_hybrid_cache()
    {
        AssertNoAssemblyReference(Core, "Microsoft.Extensions.Caching.Hybrid");
        AssertNoDependency(Core, "Microsoft.Extensions.Caching.Hybrid");
    }

    [Fact]
    public void Library_path_gate_must_be_a_sealed_concrete_infrastructure_type_with_no_port_or_interface()
    {
        var gate = typeof(MovieLibraryPathMigrationGate);

        Assert.Equal("LamuFlix.Infrastructure.Persistence", gate.Namespace);
        Assert.True(gate.IsSealed, "MovieLibraryPathMigrationGate must be sealed.");
        Assert.True(gate.IsClass, "MovieLibraryPathMigrationGate must be a concrete class.");
        Assert.Empty(gate.GetInterfaces());
        Assert.NotNull(gate.FullName);
        Assert.Same(typeof(MovieLibraryPathMigrationGate), gate.Assembly.GetType(gate.FullName, throwOnError: true));

        var gatePorts = Types.InAssembly(Core)
            .That()
            .ResideInNamespace("LamuFlix.Core.Ports")
            .And()
            .HaveNameMatching("LibraryPath|MigrationGate|MovieLibraryPath")
            .GetTypes()
            .ToList();
        Assert.Empty(gatePorts);

        var infrastructurePorts = Types.InAssembly(typeof(MovieLibraryPathMigrationGate).Assembly)
            .That()
            .HaveNameMatching("ILibraryPath|IMigrationGate|IMovieLibraryPath")
            .GetTypes()
            .ToList();
        Assert.Empty(infrastructurePorts);
    }

    [Fact]
    public void Derived_profile_caching_must_stay_behind_the_single_existing_port()
    {
        var profilePorts = Types.InAssembly(Core)
            .That()
            .ResideInNamespace("LamuFlix.Core.Ports")
            .And()
            .HaveNameMatching("RecommendationProfile")
            .GetTypes()
            .Select(type => type.FullName)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
        Assert.Equal(["LamuFlix.Core.Ports.IRecommendationProfileSource"], profilePorts);

        var coreHybridTypes = Types.InAssembly(Core)
            .That()
            .HaveNameMatching("Hybrid")
            .GetTypes()
            .Select(type => type.FullName)
            .ToList();
        Assert.Empty(coreHybridTypes);

        var infrastructure = typeof(HybridCachedRecommendationProfileSource).Assembly;
        var cachedAdapter = infrastructure.GetType(
            "LamuFlix.Infrastructure.Persistence.HybridCachedRecommendationProfileSource",
            throwOnError: false);
        Assert.NotNull(cachedAdapter);
        Assert.Contains(typeof(IRecommendationProfileSource), cachedAdapter.GetInterfaces());
    }

    [Fact]
    public void Core_must_not_depend_on_http_client_types()
    {
        var httpClientTypes = HttpClientTypeNames();
        Assert.NotEmpty(httpClientTypes);
        Assert.Contains("System.Net.Http.HttpClient", httpClientTypes);

        var result = Types.InAssembly(Core)
            .ShouldNot()
            .HaveDependencyOnAny(httpClientTypes)
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Core_must_not_depend_on_process_or_process_start_info()
    {
        var result = Types.InAssembly(Core)
            .ShouldNot()
            .HaveDependencyOnAny("System.Diagnostics.Process", "System.Diagnostics.ProcessStartInfo")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    private static string[] HttpClientTypeNames()
    {
        return
        [
            .. typeof(HttpMessageInvoker).Assembly.GetExportedTypes()
                .Where(IsHttpClientType)
                .Select(static type => type.FullName)
                .OfType<string>(),
        ];
    }

    private static bool IsHttpClientType(Type type) =>
        typeof(HttpMessageInvoker).IsAssignableFrom(type) || typeof(HttpMessageHandler).IsAssignableFrom(type);

    private static void AssertActivitySourceNamesStayInCore()
    {
        Assert.Equal("RabbitMQ.Client.Publisher", TelemetryConstants.RabbitMqPublisherActivitySourceName);
        Assert.Equal("RabbitMQ.Client.Subscriber", TelemetryConstants.RabbitMqSubscriberActivitySourceName);
    }

    private static void AssertNoAssemblyReference(Assembly assembly, string dependency)
    {
        var match = assembly.GetReferencedAssemblies()
            .Select(static reference => reference.Name)
            .FirstOrDefault(name => name?.StartsWith(dependency, StringComparison.Ordinal) == true);
        Assert.Null(match);
    }

    private static void AssertNoDependency(Assembly assembly, string dependency)
    {
        var result = Types.InAssembly(assembly)
            .ShouldNot()
            .HaveDependencyOn(dependency)
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    private static void AssertNoDependencyExcept(Assembly assembly, string dependency, string excludedTypeName)
    {
        var result = Types.InAssembly(assembly)
            .That()
            .DoNotHaveName(excludedTypeName)
            .ShouldNot()
            .HaveDependencyOn(dependency)
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    private static void AssertSealed(Assembly core, string namePattern, string validName, string violatingName)
    {
        var coreResult = Types.InAssembly(core)
            .That()
            .HaveNameMatching(namePattern)
            .And()
            .AreNotInterfaces()
            .Should()
            .BeSealed()
            .GetResult();
        Assert.True(coreResult.IsSuccessful, Describe(coreResult));

        var valid = Types.InAssembly(Fixtures)
            .That()
            .HaveName(validName)
            .Should()
            .BeSealed()
            .GetResult();
        Assert.True(valid.IsSuccessful, Describe(valid));

        var violating = Types.InAssembly(Fixtures)
            .That()
            .HaveName(violatingName)
            .Should()
            .BeSealed()
            .GetResult();
        Assert.False(violating.IsSuccessful);
    }

    private static IReadOnlyList<string> FindPortViolations(
        Assembly assembly,
        string featuresRoot,
        string portsNamespace,
        string domainNamespace,
        string pipelineNamespace)
    {
        return
        [
            .. from featureType in Types.InAssembly(assembly).That().ResideInNamespaceStartingWith(featuresRoot)
                .GetTypes()
            let ownNamespace = featureType.Namespace ??
                               throw new InvalidOperationException($"Feature type {featureType.Name} has no namespace.")
            let result = Types.InAssembly(assembly)
                .That()
                .ResideInNamespace(ownNamespace)
                .And()
                .HaveName(featureType.Name)
                .Should()
                .OnlyHaveDependenciesOn(ownNamespace, portsNamespace, domainNamespace, pipelineNamespace,
                    "LamuFlix.Core.Library", "LamuFlix.Core.Options", "System",
                    "Microsoft.Extensions.AI", "Microsoft.Extensions.Logging",
                    "Microsoft.Extensions.Logging.Abstractions",
                    "Microsoft.Extensions.Options", "Ardalis.SmartEnum")
                .GetResult()
            where !result.IsSuccessful
            select featureType.FullName ?? featureType.Name
        ];
    }

    private sealed class StubMediaPort : IMediaPort
    {
        public string Title => "stub";
    }

    private static void AssertNoHandlerShapeViolations(Assembly assembly)
    {
        var violations = FindHandlerShapeViolations(assembly);
        Assert.True(violations.Count == 0, string.Join(", ", violations));
    }

    private static List<HandlerShapeViolation> FindHandlerShapeViolations(Assembly assembly)
    {
        var violations = new List<HandlerShapeViolation>();
        foreach (var type in DefinedTypes(assembly))
        {
            if (type is not { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false })
            {
                continue;
            }

            foreach (var handlerInterface in ClosedHandlerInterfaces(type))
            {
                CollectHandlerShapeViolations(violations, type, handlerInterface);
            }
        }

        return violations;
    }

    private static void CollectHandlerShapeViolations(
        List<HandlerShapeViolation> violations,
        Type handler,
        Type handlerInterface)
    {
        if (!handler.IsSealed)
        {
            violations.Add(new HandlerShapeViolation(handler.Name, "handler is not sealed"));
        }

        var request = handlerInterface.GenericTypeArguments[0];
        if (!request.IsSealed)
        {
            violations.Add(new HandlerShapeViolation(handler.Name, "request is not sealed"));
        }

        if (!IsRecord(request))
        {
            violations.Add(new HandlerShapeViolation(handler.Name, "request is not a record"));
        }
    }

    private static IEnumerable<Type> ClosedHandlerInterfaces(Type type)
    {
        return type.GetInterfaces().Where(candidate =>
            candidate.IsGenericType
            && !candidate.IsGenericTypeDefinition
            && (candidate.GetGenericTypeDefinition() == typeof(ICommandHandler<,>)
                || candidate.GetGenericTypeDefinition() == typeof(IQueryHandler<,>)));
    }

    private static IEnumerable<Type> DefinedTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.OfType<Type>();
        }
    }

    private static bool IsRecord(Type type) =>
        type.GetMethod("<Clone>$", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is not null;

    private readonly record struct HandlerShapeViolation(string HandlerName, string Reason);

    private static IReadOnlyList<Assembly> ProductionApplicationAssemblies()
    {
        var outputDirectory = new DirectoryInfo(AppContext.BaseDirectory);
        var solutionRoot = FindSolutionRoot(outputDirectory)
            ?? throw new FileNotFoundException("LamuFlix.sln was not found above the test output directory.");
        var appHostPath = Path.Combine(
            solutionRoot.FullName,
            "src",
            "LamuFlix.AppHost",
            "bin",
            outputDirectory.Parent?.Name ?? "Debug",
            outputDirectory.Name,
            "LamuFlix.AppHost.dll");
        if (!File.Exists(appHostPath))
        {
            throw new FileNotFoundException("LamuFlix.AppHost.dll was not built.", appHostPath);
        }

        return
        [
            Core,
            typeof(GlobalExceptionHandler).Assembly,
            Assembly.LoadFrom(appHostPath),
            typeof(MovieLibraryPathMigrationGate).Assembly,
            typeof(ServiceDefaultsExtensions).Assembly,
        ];
    }

    private static DirectoryInfo? FindSolutionRoot(DirectoryInfo directory)
    {
        for (var current = directory; current is not null; current = current.Parent)
        {
            if (File.Exists(Path.Combine(current.FullName, "LamuFlix.sln")))
            {
                return current;
            }
        }

        return null;
    }

    private static IReadOnlyList<string> FindHelperNamespaceViolations(Assembly assembly)
    {
        return
        [
            .. Types.InAssembly(assembly)
                .That()
                .ResideInNamespaceMatching(HelperNamespacePattern)
                .GetTypes()
                .Select(FullNameOf)
                .OrderBy(name => name, StringComparer.Ordinal),
        ];
    }

    private static IReadOnlyList<string> FindEfPlacementViolations(
        Assembly assembly,
        string persistenceRoot,
        IReadOnlyCollection<string> allowedFullTypeNames)
    {
        var allowed = allowedFullTypeNames.ToHashSet(StringComparer.Ordinal);
        return
        [
            .. Types.InAssembly(assembly)
                .That()
                .HaveDependencyOnAny(EfDependencyNames)
                .GetTypes()
                .Where(type => !ResidesUnder(type.Namespace, persistenceRoot)
                    && !allowed.Contains(FullNameOf(type)))
                .Select(FullNameOf)
                .OrderBy(name => name, StringComparer.Ordinal),
        ];
    }

    private static bool ResidesUnder(string? @namespace, string root) =>
        @namespace is not null
        && (@namespace.Equals(root, StringComparison.Ordinal)
            || @namespace.StartsWith(root + ".", StringComparison.Ordinal));

    private static string FullNameOf(Type type) => type.FullName ?? type.Name;

    private static string Describe(ArchitectureResult result)
    {
        IReadOnlyList<string>? names = result.FailingTypeNames;
        return names is null ? "architecture rule failed" : string.Join(", ", names);
    }
}
