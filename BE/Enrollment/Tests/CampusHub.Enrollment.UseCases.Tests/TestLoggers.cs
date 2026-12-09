using Arc4u.Dependency;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Dev4u.CampusHub.Enrollment.UseCases.Tests;

/// <summary>
/// Arc4u loggers for the use cases (<c>logger.Business()</c> needs the Arc4u wrapper, a mock is not enough),
/// writing to Serilog with the events kept in <see cref="Events"/>.
/// </summary>
internal sealed class TestLoggers : ILogEventSink
{
    private readonly ServiceProvider _provider;

    public TestLoggers()
    {
        var serilog = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(this).CreateLogger();
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddSerilog(serilog, dispose: true));
        services.AddILogger();
        _provider = services.BuildServiceProvider();
    }

    public List<LogEvent> Events { get; } = [];

    public ILogger<T> For<T>() => _provider.GetRequiredService<ILogger<T>>();

    public void Emit(LogEvent logEvent) => Events.Add(logEvent);
}
