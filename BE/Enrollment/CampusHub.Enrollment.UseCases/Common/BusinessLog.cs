using Microsoft.Extensions.Logging;

namespace Dev4u.CampusHub.Enrollment.UseCases.Common;

/// <summary>
/// The business events of enrollments, written with <c>logger.Business()</c>: they are kept in the business log (MongoDB)
/// and shown to administrators. Identifiers and codes only, never names or emails.
/// </summary>
internal static partial class BusinessLog
{
    [LoggerMessage(EventId = 2101, Level = LogLevel.Information, Message = "Enrollment {EnrollmentId} of student {StudentId} confirmed in course {CourseId}")]
    public static partial void LogEnrollmentConfirmed(this ILogger logger, Guid enrollmentId, string studentId, Guid courseId);

    [LoggerMessage(EventId = 2102, Level = LogLevel.Warning, Message = "Enrollment {EnrollmentId} of student {StudentId} in course {CourseId} rejected: {ReasonCode}")]
    public static partial void LogEnrollmentRejected(this ILogger logger, Guid enrollmentId, string studentId, Guid courseId, string reasonCode);

    [LoggerMessage(EventId = 2103, Level = LogLevel.Information, Message = "Enrollment {EnrollmentId} in course {CourseId} cancelled by student {StudentId}")]
    public static partial void LogEnrollmentCancelled(this ILogger logger, Guid enrollmentId, Guid courseId, string studentId);
}
