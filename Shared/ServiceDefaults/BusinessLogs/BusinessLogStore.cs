using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using MongoDB.Bson;
using MongoDB.Driver;
using Serilog;
using Serilog.Configuration;
using Serilog.Events;

namespace Dev4u.CampusHub.BusinessLogs;

/// <summary>A page of business log entries, newest first.</summary>
public sealed record BusinessLogQuery(DateTime? From = null, DateTime? To = null, string? Application = null, string? MinimumLevel = null,
                                      string? Search = null, int Limit = 500);

/// <summary>
/// The shared <c>business_logs</c> collection (connection string <c>CampusHub_Logs</c>): written by every service through
/// <see cref="BusinessLogSink"/>, read by the admin API.
/// </summary>
public static class BusinessLogStore
{
    public const string ConnectionStringName = "CampusHub_Logs";
    public const string CollectionName = "business_logs";

    /// <summary>How long entries are kept (TTL index).</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(90);

    private static readonly string[] Levels = ["Verbose", "Debug", "Information", "Warning", "Error", "Fatal"];

    // One client per connection string for the whole process, as the driver recommends (the sink and the API share it).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, MongoClient> Clients = new(StringComparer.Ordinal);

    public static IMongoCollection<BusinessLogEntry> Open(string connectionString)
    {
        var url = MongoUrl.Create(connectionString);
        return Clients.GetOrAdd(connectionString, _ => new MongoClient(MongoClientSettings.FromUrl(url)))
            .GetDatabase(url.DatabaseName ?? "CampusHub_Logs")
            .GetCollection<BusinessLogEntry>(CollectionName);
    }

    /// <summary>Time (TTL and sort), and service + time for the per-service view. Idempotent.</summary>
    public static Task EnsureIndexesAsync(IMongoCollection<BusinessLogEntry> collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(collection);
        var keys = Builders<BusinessLogEntry>.IndexKeys;
        return collection.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<BusinessLogEntry>(keys.Descending(e => e.Time), new CreateIndexOptions { Name = "time_ttl", ExpireAfter = Retention }),
            new CreateIndexModel<BusinessLogEntry>(keys.Ascending(e => e.Application).Descending(e => e.Time), new CreateIndexOptions { Name = "application_time" }),
        ], cancellationToken);
    }

    /// <summary>Entries matching the query, newest first (at most 2000).</summary>
    public static async Task<IReadOnlyList<BusinessLogEntry>> QueryAsync(IMongoCollection<BusinessLogEntry> collection, BusinessLogQuery query,
                                                                         CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(query);
        var f = Builders<BusinessLogEntry>.Filter;
        var filter = f.Empty;
        if (query.From is { } from) filter &= f.Gte(e => e.Time, from.ToUniversalTime());
        if (query.To is { } to) filter &= f.Lt(e => e.Time, to.ToUniversalTime());
        if (!string.IsNullOrWhiteSpace(query.Application)) filter &= f.Eq(e => e.Application, query.Application);
        if (query.MinimumLevel is { } level && Array.IndexOf(Levels, level) is var index and > 0)
        {
            filter &= f.In(e => e.Level, Levels[index..]);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            // A plain "contains", case-insensitive: the term is escaped, so it is never a pattern from the caller.
            filter &= f.Regex(e => e.Message, new BsonRegularExpression(Regex.Escape(query.Search.Trim()), "i"));
        }

        return await collection.Find(filter).SortByDescending(e => e.Time).Limit(Math.Clamp(query.Limit, 1, 2000))
                               .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Adds the business log sink when the <c>CampusHub_Logs</c> connection string is set: only <c>logger.Business()</c> events,
    /// written in batches of up to 100 every 2 seconds, 10 000 events at most in memory if MongoDB is down.
    /// </summary>
    public static LoggerConfiguration BusinessLogs(this LoggerSinkConfiguration writeTo, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(writeTo);
        ArgumentNullException.ThrowIfNull(configuration);
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return writeTo.Sink(new NoSink());
        }

        var sink = new BusinessLogSink(Open(connectionString));
        return writeTo.Logger(business => business
            .Filter.ByIncludingOnly(BusinessLogSink.IsBusiness)
            .WriteTo.Sink(sink, new Serilog.Configuration.BatchingOptions
            {
                BatchSizeLimit = 100,
                BufferingTimeLimit = TimeSpan.FromSeconds(2),
                QueueLimit = 10_000,
            }));
    }

    private sealed class NoSink : Serilog.Core.ILogEventSink
    {
        public void Emit(LogEvent logEvent) { }
    }
}
