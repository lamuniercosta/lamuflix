using Xunit;

namespace LamuFlix.IntegrationTests;

[CollectionDefinition(nameof(ApiEndToEndCollection))]
public sealed class ApiEndToEndCollection : ICollectionFixture<ApiEndToEndFixture>;
