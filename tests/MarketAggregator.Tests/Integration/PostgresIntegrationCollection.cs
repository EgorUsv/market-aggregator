namespace MarketAggregator.Tests.Integration;

[CollectionDefinition(Name)]
public sealed class PostgresIntegrationCollection : ICollectionFixture<PostgresContainerFixture>
{
    public const string Name = "Postgres integration";
}
