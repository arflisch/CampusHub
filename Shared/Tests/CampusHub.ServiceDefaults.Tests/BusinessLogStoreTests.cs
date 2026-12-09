using AwesomeAssertions;
using Dev4u.CampusHub.BusinessLogs;
using Microsoft.Extensions.Configuration;
using MongoDB.Driver;
using Serilog;
using Testcontainers.MongoDb;
using Xunit;

namespace Dev4u.CampusHub.ServiceDefaults.Tests;

/// <summary>The business log end to end on a real MongoDB: Serilog → sink (batched) → collection → admin query.</summary>
public sealed class BusinessLogStoreTests : IAsyncLifetime
{
    private readonly MongoDbContainer _container = new MongoDbBuilder("mongo:8.0").Build();
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        _connectionString = new MongoUrlBuilder(_container.GetConnectionString())
        {
            DatabaseName = $"logs_{Guid.NewGuid():N}",
            AuthenticationSource = "admin",
        }.ToString();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    [Fact]
    public async Task Only_business_events_are_stored_with_their_properties_and_can_be_queried()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"ConnectionStrings:{BusinessLogStore.ConnectionStringName}"] = _connectionString })
            .Build();
        var courseId = Guid.NewGuid();

        // The category as the Arc4u logger writes it (a name), as a number, and a technical event that must be ignored.
        using (var logger = new LoggerConfiguration().MinimumLevel.Verbose()
                   .Enrich.WithProperty("Application", "CampusHub.Catalog")
                   .WriteTo.BusinessLogs(configuration).CreateLogger())
        {
            logger.ForContext("Category", "Business").Information("Course {CourseCode} ({CourseId}) published by teacher {TeacherId}", "DOTNET-101", courseId, "tch-1");
            logger.ForContext("Category", 2).Warning("Course {CourseCode} ({CourseId}) cancelled by teacher {TeacherId}", "DAPR-301", Guid.NewGuid(), "tch-2");
            logger.ForContext("Category", "Technical").Information("Start the Api process.");
        } // disposing flushes the pending batch

        var collection = BusinessLogStore.Open(_connectionString);
        var all = await BusinessLogStore.QueryAsync(collection, new BusinessLogQuery(), CancellationToken.None);
        all.Should().HaveCount(2);
        all[0].Level.Should().Be("Warning", "newest first");

        var published = all.Single(e => e.Level == "Information");
        published.Application.Should().Be("CampusHub.Catalog");
        published.Properties["CourseId"].AsString.Should().Be(courseId.ToString());
        published.Properties["CourseCode"].AsString.Should().Be("DOTNET-101");
        published.Message.Should().Contain("DOTNET-101");

        (await BusinessLogStore.QueryAsync(collection, new BusinessLogQuery(MinimumLevel: "Warning"), CancellationToken.None))
            .Should().ContainSingle().Which.Message.Should().Contain("DAPR-301");
        (await BusinessLogStore.QueryAsync(collection, new BusinessLogQuery(Search: "dotnet-101"), CancellationToken.None))
            .Should().ContainSingle("the search ignores case");
        (await BusinessLogStore.QueryAsync(collection, new BusinessLogQuery(Search: ".*"), CancellationToken.None))
            .Should().BeEmpty("the search term is text, never a pattern");

        var indexes = await (await collection.Indexes.ListAsync()).ToListAsync();
        indexes.Should().Contain(i => i["name"] == "time_ttl" && i["expireAfterSeconds"].ToDouble() == BusinessLogStore.Retention.TotalSeconds);
    }

    [Fact]
    public void Without_a_connection_string_nothing_is_written()
    {
        var configuration = new ConfigurationBuilder().Build();
        using var logger = new LoggerConfiguration().WriteTo.BusinessLogs(configuration).CreateLogger();

        var log = () => logger.ForContext("Category", "Business").Information("Course {CourseId} published", Guid.NewGuid());

        log.Should().NotThrow();
    }
}
