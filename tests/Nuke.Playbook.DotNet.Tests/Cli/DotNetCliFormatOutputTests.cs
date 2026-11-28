using System;
using System.Collections.Generic;
using System.Globalization;
using AwesomeAssertions;
using Nuke.Playbook.DotNet.Cli.Internal;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace Nuke.Playbook.DotNet.Tests.Cli;

// What the build log gets from `dotnet format`: on a clean run it says things that are not about the code (and a CI log shows them as errors), so its output
// is only logged when it finds something to fix. Serilog's logger is process-wide, so these do not run beside other tests that swap it.
[Collection(nameof(DotNetCliFormatOutputTests))]
public class DotNetCliFormatOutputTests
{
    private readonly DotNetCli _cli = new();

    private IReadOnlyList<string> LogOf(DotNetProject project, bool verifyOnly)
    {
        this._cli.CreateSolution(project.SolutionFile);
        this._cli.AddProjectToSolution(project.SolutionFile, project.ProjectFile);
        this._cli.Restore(project.SolutionFile);
        var sink = new ListSink();
        var original = Log.Logger;
        Log.Logger = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(sink).CreateLogger();

        try
        {
            this._cli.Format(project.SolutionFile, verifyOnly);
        }
        finally
        {
            Log.Logger = original;
        }

        return sink.Messages;
    }

    [Fact]
    public void Format_OnACleanRun_LogsNoneOfTheFormattersOutput()
    {
        using var project = new DotNetProject();

        var log = this.LogOf(project, verifyOnly: true);

        log.Should().NotContain(m => m.Contains("Formatted", StringComparison.Ordinal) || m.Contains("Format complete", StringComparison.Ordinal));
        log.Should().Contain(m => m.Contains("found nothing to change", StringComparison.Ordinal));
    }

    [Fact]
    public void Format_WhenSomethingNeedsFixing_LogsWhatTheFormatterSaid()
    {
        using var project = new DotNetProject("namespace Lib;\n\npublic class Class1\n{\n        public int Value;\n}\n");

        var log = this.LogOf(project, verifyOnly: true);

        log.Should().Contain(m => m.Contains("Class1.cs", StringComparison.Ordinal), "the formatter names the file it wants changed");
        log.Should().NotContain(m => m.Contains("found nothing to change", StringComparison.Ordinal));
    }

    private sealed class ListSink : ILogEventSink
    {
        public List<string> Messages { get; } = [];

        public void Emit(LogEvent logEvent) => this.Messages.Add(logEvent.RenderMessage(CultureInfo.InvariantCulture));
    }
}
