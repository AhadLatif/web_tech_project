using Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Api.Tests.Collaboration;

// Share database initialization across collaboration tests.
[CollectionDefinition(nameof(CollaborationDatabaseFixture))]
public sealed class CollaborationDatabaseCollection
    : ICollectionFixture<CollaborationDatabaseFixture>
{
}

public sealed class CollaborationDatabaseFixture : IAsyncLifetime
{
    public HealthEndpointTests.ApiFactory Factory { get; } = new();

    public async Task InitializeAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();

        var db = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Factory.DisposeAsync().AsTask();
}
