using Arc4u.Diagnostics;
using MongoDB.Bson;
using MongoDB.Driver;
using Serilog.Core;
using Serilog.Events;

namespace Dev4u.CampusHub.BusinessLogs;

/// <summary>
/// Writes the Arc4u <see cref="MessageCategory.Business"/> events to MongoDB, in batches (Serilog's batching runs it off the
/// request path). The Arc4u standard properties become fields; the others are kept in <see cref="BusinessLogEntry.Properties"/>.
/// A failed write is reported to Serilog's SelfLog and retried by the batching layer: logging never breaks a request.
/// </summary>
public sealed class BusinessLogSink(IMongoCollection<BusinessLogEntry> collection) : IBatchedLogEventSink
{
    private static readonly HashSet<string> Standard =
    [
        LoggingConstants.Category, LoggingConstants.Application, LoggingConstants.Class, LoggingConstants.MethodName,
        LoggingConstants.ActivityId, LoggingConstants.Identity, LoggingConstants.ProcessId, LoggingConstants.ThreadId,
        LoggingConstants.Stacktrace, "SourceContext", "MachineName", "State", "{OriginalFormat}",
    ];

    private int _indexesReady;

    /// <summary>True for an event logged with <c>logger.Business()</c>, whatever form the category reached Serilog in (name, number or enum).</summary>
    public static bool IsBusiness(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        return logEvent.Properties.TryGetValue(LoggingConstants.Category, out var value)
               && Helper.GetCategory(value) is { } category
               && category.HasFlag(MessageCategory.Business);
    }

    public async Task EmitBatchAsync(IReadOnlyCollection<LogEvent> batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        if (Interlocked.Exchange(ref _indexesReady, 1) == 0)
        {
            await BusinessLogStore.EnsureIndexesAsync(collection, CancellationToken.None).ConfigureAwait(false);
        }

        await collection.InsertManyAsync(batch.Select(ToEntry), new InsertManyOptions { IsOrdered = false }).ConfigureAwait(false);
    }

    public Task OnEmptyBatchAsync() => Task.CompletedTask;

    /// <summary>Maps a Serilog event to the stored document.</summary>
    public static BusinessLogEntry ToEntry(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        string? Text(string name) => logEvent.Properties.TryGetValue(name, out var v) && v is ScalarValue { Value: { } s } ? s.ToString() : null;

        var properties = new BsonDocument();
        foreach (var (name, value) in logEvent.Properties)
        {
            if (!Standard.Contains(name)) properties[name] = ToBson(value);
        }

        return new BusinessLogEntry
        {
            Id = ObjectId.GenerateNewId(),
            Time = logEvent.Timestamp.UtcDateTime,
            Level = logEvent.Level.ToString(),
            Message = logEvent.RenderMessage(System.Globalization.CultureInfo.InvariantCulture),
            Template = logEvent.MessageTemplate.Text,
            Application = Text(LoggingConstants.Application),
            Class = Text(LoggingConstants.Class),
            Method = Text(LoggingConstants.MethodName),
            Identity = Text(LoggingConstants.Identity),
            TraceId = Text(LoggingConstants.ActivityId) ?? logEvent.TraceId?.ToHexString(),
            Exception = logEvent.Exception?.ToString(),
            Properties = properties,
        };
    }

    private static BsonValue ToBson(LogEventPropertyValue value) => value switch
    {
        ScalarValue { Value: null } => BsonNull.Value,
        ScalarValue { Value: string s } => s,
        ScalarValue { Value: bool b } => b,
        ScalarValue { Value: int i } => i,
        ScalarValue { Value: long l } => l,
        ScalarValue { Value: double d } => d,
        ScalarValue { Value: decimal m } => new BsonDecimal128(m),
        ScalarValue { Value: DateTime t } => t.ToUniversalTime(),
        ScalarValue { Value: DateTimeOffset t } => t.UtcDateTime,
        ScalarValue { Value: var other } => Convert.ToString(other, System.Globalization.CultureInfo.InvariantCulture),
        SequenceValue sequence => new BsonArray(sequence.Elements.Select(ToBson)),
        StructureValue structure => new BsonDocument(structure.Properties.Select(p => new BsonElement(p.Name, ToBson(p.Value)))),
        DictionaryValue dictionary => new BsonDocument(dictionary.Elements.Select(e => new BsonElement(Convert.ToString(e.Key.Value, System.Globalization.CultureInfo.InvariantCulture) ?? "", ToBson(e.Value)))),
        _ => value.ToString(),
    };
}
