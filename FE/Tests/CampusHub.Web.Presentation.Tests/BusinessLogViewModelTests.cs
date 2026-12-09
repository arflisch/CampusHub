using AwesomeAssertions;
using Dev4u.CampusHub.Web.Presentation.Models;
using Dev4u.CampusHub.Web.Presentation.Services;
using Dev4u.CampusHub.Web.Presentation.ViewModels;
using FluentResults;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Dev4u.CampusHub.Web.Presentation.Tests;

public class BusinessLogViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 10, 0, 0, TimeSpan.Zero);
    private readonly FakeTimeProvider _time = new(Now);
    private readonly FakeBusinessLogService _log = new();
    private readonly BusinessLogViewModel _sut;

    public BusinessLogViewModelTests() => _sut = new BusinessLogViewModel(_log, _time);

    private static BusinessLogItem Item(DateTimeOffset time, string message, string service = "CampusHub.Enrollment") =>
        new(time, "Information", message, service, "trace") { Properties = new Dictionary<string, string> { ["CourseId"] = "c-1" } };

    [Fact]
    public async Task Live_appends_the_entries_written_since_the_newest_one()
    {
        var first = Item(Now.AddMinutes(-5), "Enrollment e-1 confirmed");
        _log.Answer([first]);
        await _sut.InitializeAsync(CancellationToken.None);

        // The server sends back the newest entry already shown ("from" is inclusive) with the new ones, newest first.
        var second = Item(Now.AddSeconds(5), "Course c-1 published", "CampusHub.Catalog");
        _log.Answer([second, first]);
        await TickAsync(expectedCalls: 2);

        _sut.Entries.Should().Equal(first, second);
        _sut.Services.Should().Equal("CampusHub.Catalog", "CampusHub.Enrollment");
        _log.LastFrom.Should().Be(first.Time);
        _sut.Deactivate();
    }

    [Fact]
    public async Task A_transient_failure_keeps_live_running()
    {
        _log.Answer([Item(Now.AddMinutes(-1), "a")]);
        await _sut.InitializeAsync(CancellationToken.None);

        _log.AnswerResult(TestData.Transient<IReadOnlyList<BusinessLogItem>>());
        await TickAsync(expectedCalls: 2);
        _log.Answer([Item(Now.AddSeconds(30), "b")]);
        await TickAsync(expectedCalls: 3);

        _sut.Entries.Select(e => e.Message).Should().Equal("a", "b");
        _sut.Deactivate();
    }

    [Fact]
    public async Task Switching_live_off_stops_asking()
    {
        _log.Answer([]);
        await _sut.InitializeAsync(CancellationToken.None);
        var live = _sut.LiveTask!;

        _sut.IsLive = false;
        await live;
        _time.Advance(BusinessLogViewModel.LiveInterval * 3);

        _log.Calls.Should().Be(1, "only the first load");
    }

    private async Task TickAsync(int expectedCalls)
    {
        _time.Advance(BusinessLogViewModel.LiveInterval);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (_log.Calls < expectedCalls || _sut.LoadCommand.IsRunning)
        {
            DateTime.UtcNow.Should().BeBefore(deadline, $"call #{expectedCalls} should have happened");
            await Task.Delay(10);
        }

        await Task.Delay(20); // let the tick apply its answer
    }
}

internal sealed class FakeBusinessLogService : IBusinessLogService
{
    private readonly Queue<Result<IReadOnlyList<BusinessLogItem>>> _answers = new();

    public int Calls { get; private set; }
    public DateTimeOffset? LastFrom { get; private set; }

    public void Answer(IReadOnlyList<BusinessLogItem> items) => _answers.Enqueue(Result.Ok(items));

    public void AnswerResult(Result<IReadOnlyList<BusinessLogItem>> result) => _answers.Enqueue(result);

    public Task<Result<IReadOnlyList<BusinessLogItem>>> ListAsync(DateTimeOffset from, string? service, CancellationToken cancellationToken)
    {
        Calls++;
        LastFrom = from;
        return Task.FromResult(_answers.Count > 0 ? _answers.Dequeue() : Result.Ok<IReadOnlyList<BusinessLogItem>>([]));
    }
}
