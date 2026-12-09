using Dev4u.CampusHub.Rights;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;

namespace Dev4u.CampusHub.BusinessLogs;

/// <summary>A business log entry as the admin page receives it.</summary>
public sealed record BusinessLogDto(DateTime Time, string Level, string Message, string? Application, string? Identity, string? TraceId,
                                    IReadOnlyDictionary<string, string> Properties, string? Exception);

public static class BusinessLogsApi
{
    /// <summary>
    /// GET frontend/business-logs: the business log of every service, newest first, for administrators
    /// (<see cref="Access.CanSeeBusinessLogs"/>). Filters: from, to, application, level (minimum), search, limit (500, at most 2000).
    /// </summary>
    public static RouteHandlerBuilder MapBusinessLogsApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var connectionString = app.Configuration.GetConnectionString(BusinessLogStore.ConnectionStringName);
        var collection = string.IsNullOrWhiteSpace(connectionString) ? null : BusinessLogStore.Open(connectionString);

        return app.MapGet("frontend/business-logs", async Task<Results<Ok<IReadOnlyList<BusinessLogDto>>, ProblemHttpResult>> (
                DateTime? from, DateTime? to, string? application, string? level, string? search, int? limit, CancellationToken cancellationToken) =>
            {
                if (collection is null)
                {
                    return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "The business log is not configured.");
                }

                var entries = await BusinessLogStore.QueryAsync(collection, new BusinessLogQuery(from, to, application, level, search, limit ?? 500),
                                                                cancellationToken).ConfigureAwait(false);
                IReadOnlyList<BusinessLogDto> dtos = [.. entries.Select(e => new BusinessLogDto(
                    DateTime.SpecifyKind(e.Time, DateTimeKind.Utc), e.Level, e.Message, e.Application, e.Identity, e.TraceId,
                    e.Properties.Elements.ToDictionary(p => p.Name, p => p.Value.IsBsonNull ? "" : p.Value.ToString() ?? ""), e.Exception))];
                return TypedResults.Ok(dtos);
            })
            .WithGroupName("frontend")
            .WithTags("Business log")
            .WithName("BusinessLogs_List")
            .WithSummary("The business log of every service, newest first (administrators).")
            .RequireAuthorization(nameof(Access.CanSeeBusinessLogs));
    }
}
