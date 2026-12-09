using Microsoft.Extensions.Logging;

namespace Dev4u.CampusHub.Catalog.UseCases.Common;

/// <summary>
/// The business events of the catalogue, written with <c>logger.Business()</c>: they are kept in the business log (MongoDB)
/// and shown to administrators. Identifiers and codes only, never names or emails.
/// </summary>
internal static partial class BusinessLog
{
    [LoggerMessage(EventId = 3101, Level = LogLevel.Information, Message = "Course {CourseCode} ({CourseId}) published by teacher {TeacherId}")]
    public static partial void LogCoursePublished(this ILogger logger, string courseCode, Guid courseId, string teacherId);

    [LoggerMessage(EventId = 3102, Level = LogLevel.Warning, Message = "Course {CourseCode} ({CourseId}) cancelled by teacher {TeacherId}")]
    public static partial void LogCourseCancelled(this ILogger logger, string courseCode, Guid courseId, string teacherId);
}
