namespace Dev4u.CampusHub.Web.Presentation.Models;

public enum CourseState
{
    Draft,
    Published,
    Closed,

    /// <summary>Cancelled by its teacher: the enrolled students were refunded.</summary>
    Cancelled,
}

/// <summary>A course as shown in the catalogue and in the teacher's list.</summary>
public sealed record CourseItem(
    Guid Id,
    string Code,
    string Title,
    string TeacherId,
    int Capacity,
    int SeatsLeft,
    int PriceInCents,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    CourseState State,
    DateTimeOffset? PublishedAt)
{
    public bool IsFull => SeatsLeft == 0;

    public bool IsFree => PriceInCents == 0;
}

/// <summary>Display of amounts, all in EUR.</summary>
public static class Money
{
    public static string Format(int cents) =>
        cents == 0 ? "Free" : (cents / 100m).ToString("0.00 €", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Where the signed-in student stands with a course of the catalogue.</summary>
public enum CourseEnrollment
{
    /// <summary>Not enrolled (or the last request was rejected): the course can be requested.</summary>
    None,

    /// <summary>A request is being processed by the saga.</summary>
    InProgress,

    /// <summary>The enrollment is confirmed.</summary>
    Enrolled,
}

/// <summary>Progress of an enrollment saga, as reported by the Enrollment service.</summary>
public enum EnrollmentState
{
    Requested,
    SeatHeld,
    Confirmed,
    Rejected,

    /// <summary>The seat is held and the course paid (paid courses only).</summary>
    Paid,

    /// <summary>Cancelled after confirmation (by the student, or because the course was cancelled) and refunded.</summary>
    Cancelled,
}

public sealed record EnrollmentItem(
    Guid Id,
    Guid CourseId,
    string? CourseTitle,
    DateTimeOffset? CourseStartsAt,
    int CoursePriceInCents,
    EnrollmentState State,
    string? RejectionCode,
    DateTimeOffset RequestedAt,
    DateTimeOffset UpdatedAt,
    string? CancellationReason = null)
{
    /// <summary>Confirmed, rejected or cancelled: the saga is over and the item no longer needs polling.</summary>
    public bool IsSettled => State is EnrollmentState.Confirmed or EnrollmentState.Rejected or EnrollmentState.Cancelled;
}

/// <summary>Somebody enrolled in one of my courses, as the teacher sees it.</summary>
public sealed record ParticipantItem(Guid EnrollmentId, string StudentId, string? StudentName, EnrollmentState State,
                                     int PriceInCents, DateTimeOffset RequestedAt)
{
    /// <summary>The name when the gateway knew it, else a shortened id.</summary>
    public string DisplayName => StudentName ?? (StudentId.Length > 8 ? $"{StudentId[..8]}…" : StudentId);
}

public enum PaymentState
{
    Captured,
    Declined,
    Refunded,
}

public sealed record PaymentItem(Guid EnrollmentId, Guid CourseId, int AmountInCents, PaymentState State, string? DeclineReason,
                                 DateTimeOffset CreatedAt, DateTimeOffset? RefundedAt);

public sealed record CertificateItem(string Number, Guid CourseId, string CourseTitle, DateTimeOffset CourseEndedAt, DateTimeOffset IssuedAt);

/// <summary>A change pushed live by the server: one of my enrollments has a new status.</summary>
public sealed record EnrollmentChange(Guid EnrollmentId, Guid CourseId, EnrollmentState State);

public sealed record NotificationItem(Guid Id, string Title, string Message, DateTimeOffset CreatedAt, bool IsRead);

/// <summary>The signed-in user and what the gateway says they may do (the services check the rights again).</summary>
/// <summary>An entry of the business log: an enrollment confirmed, a course published… written by a service.</summary>
public sealed record BusinessLogItem(DateTimeOffset Time, string Level, string Message, string? Service, string? TraceId)
{
    /// <summary>The user id when it happened in a user's request.</summary>
    public string? Identity { get; init; }

    /// <summary>The structured values of the event (CourseId, EnrollmentId…).</summary>
    public IReadOnlyDictionary<string, string>? Properties { get; init; }

    /// <summary>The exception, with its stack trace, when the entry is an error.</summary>
    public string? Exception { get; init; }

    // Properties is compared by content, so an entry that comes back from the server equals the one already shown.
    public bool Equals(BusinessLogItem? other) =>
        other is not null && Time == other.Time && Level == other.Level && Message == other.Message && Service == other.Service
        && TraceId == other.TraceId && Identity == other.Identity && Exception == other.Exception
        && (Properties ?? Empty).Count == (other.Properties ?? Empty).Count
        && (Properties ?? Empty).All(p => other.Properties!.TryGetValue(p.Key, out var v) && v == p.Value);

    public override int GetHashCode() => HashCode.Combine(Time, Level, Message, Service, TraceId);

    private static readonly IReadOnlyDictionary<string, string> Empty = new Dictionary<string, string>();
}

/// <summary>The period of the business log page.</summary>
public enum BusinessLogPeriod { LastDay, LastWeek, LastMonth }

public sealed record CurrentUser(string UserId, string DisplayName, bool IsTeacher = false, bool IsAdmin = false);
