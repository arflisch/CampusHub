using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Dev4u.CampusHub.BusinessLogs;

/// <summary>
/// A business log entry as stored in the shared <c>business_logs</c> collection: one document per
/// <c>logger.Business()</c> event of any service. Identifiers only, never personal data (see the sink).
/// </summary>
public sealed class BusinessLogEntry
{
    [BsonId]
    public ObjectId Id { get; init; }

    /// <summary>When the event happened (UTC). Also the TTL field of the collection.</summary>
    public DateTime Time { get; init; }

    /// <summary>Serilog level name: Verbose, Debug, Information, Warning, Error, Fatal.</summary>
    public string Level { get; init; } = "Information";

    /// <summary>The rendered message.</summary>
    public string Message { get; init; } = "";

    /// <summary>The message template, to group the same event across values.</summary>
    public string Template { get; init; } = "";

    /// <summary>The service that wrote the entry (Serilog "Application" property).</summary>
    public string? Application { get; init; }

    public string? Class { get; init; }
    public string? Method { get; init; }

    /// <summary>The user id (token "sub") when the event happened in a user's request.</summary>
    public string? Identity { get; init; }

    /// <summary>The W3C trace id: links the entry to its distributed trace.</summary>
    public string? TraceId { get; init; }

    public string? Exception { get; init; }

    /// <summary>The other structured properties of the event (CourseId, EnrollmentId…).</summary>
    public BsonDocument Properties { get; init; } = [];
}
