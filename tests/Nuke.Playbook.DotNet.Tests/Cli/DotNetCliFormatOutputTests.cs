using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AwesomeAssertions;
using Nuke.Playbook.DotNet.Cli.Internal;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace Nuke.Playbook.DotNet.Tests.Cli;

// What the build log gets from `dotnet format`: on a clean run it says things that are not about the code (and a CI log shows them as errors), so its output
// is only logged when it finds something to fix. Serilog's logger is process-wide, so these run alone, after every other test in the assembly (see
// ProcessWideLoggerCollection): anything else that logs would otherwise be logged into the logger these swap in.
[Collection(ProcessWideLoggerCollection.Name)]
public class DotNetCliFormatOutputTests
{
    private readonly DotNetCli _cli = new();

    private IReadOnlyList<(LogEventLevel Level, string Message)> EventsOf(DotNetProject project, bool verifyOnly)
    {
        this._cli.CreateSolution(project.SolutionFile);
        this._cli.AddProjectsToSolution(project.SolutionFile, [project.ProjectFile]);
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

        return sink.Events;
    }

    [Fact]
    public void Format_OnACleanRun_LogsNoneOfTheFormattersOutput()
    {
        using var project = new DotNetProject();

        var log = this.EventsOf(project, verifyOnly: true).Select(e => e.Message).ToArray();

        log.Should().NotContain(m => m.Contains("Formatted", StringComparison.Ordinal) || m.Contains("Format complete", StringComparison.Ordinal));
        log.Should().Contain(m => m.Contains("found nothing to change", StringComparison.Ordinal));
    }

    [Fact]
    public void Format_WhenSomethingNeedsFixing_LogsWhatTheFormatterSaid()
    {
        using var project = new DotNetProject("namespace Lib;\n\npublic class Class1\n{\n        public int Value;\n}\n");

        var log = this.EventsOf(project, verifyOnly: true).Select(e => e.Message).ToArray();

        log.Should().Contain(m => m.Contains("Class1.cs", StringComparison.Ordinal), "the formatter names the file it wants changed");
        log.Should().NotContain(m => m.Contains("found nothing to change", StringComparison.Ordinal));
    }

    [Fact]
    public void Format_WhenSomethingNeedsFixing_LogsEachProblemAsAnErrorOnItsOwnAndNothingElseAsOne()
    {
        using var project = new DotNetProject("namespace Lib;\n\npublic class Class1\n{\n        public int Value;\n}\n");

        var events = this.EventsOf(project, verifyOnly: true);

        var errors = events.Where(e => e.Level == LogEventLevel.Error && e.Message.Contains(project.Folder.ToString(), StringComparison.Ordinal)).Select(e => e.Message).ToArray();
        errors.Should().NotBeEmpty().And.OnlyContain(m => m.Contains("Class1.cs", StringComparison.Ordinal) && m.Contains(": error ", StringComparison.Ordinal), "only the problems are errors");
        errors.Should().NotContain(m => m.Contains('[', StringComparison.Ordinal) && m.Contains("proj]", StringComparison.Ordinal), "the project a problem was found through is left off");
    }

    [Theory]
    [InlineData("/work/repo/src/Lib/Class1.cs(1,1): error IMPORTS: Fix imports ordering. [/work/repo/src/Lib/Lib.csproj]", "/work/repo", "src/Lib/Class1.cs(1,1): error IMPORTS: Fix imports ordering.")]
    [InlineData("/work/repo/src/Lib/Class1.cs(12,5): warning IDE0005: Using directive is unnecessary. [/work/repo/src/Lib/Lib.csproj]", "/work/repo/", "src/Lib/Class1.cs(12,5): warning IDE0005: Using directive is unnecessary.")]
    [InlineData("/elsewhere/Class1.cs(3,7): error WHITESPACE: Fix whitespace formatting. Replace 4 characters with '\\n'.", "/work/repo", "/elsewhere/Class1.cs(3,7): error WHITESPACE: Fix whitespace formatting. Replace 4 characters with '\\n'.")]
    [InlineData("/work/repo/src/Lib/Class1.cs(1,1): error IMPORTS: Fix imports ordering.", null, "/work/repo/src/Lib/Class1.cs(1,1): error IMPORTS: Fix imports ordering.")]
    public void TidyDiagnostic_GivesTheProblemAsOneShortLine(string line, string? workspace, string expected)
    {
        DotNetCli.TidyDiagnostic(line, workspace).Should().Be(expected);
    }

    [Theory]
    [InlineData("Warnings were encountered while loading the workspace. Set the verbosity option to the 'diagnostic' level to log warnings.")]
    [InlineData("Formatted 0 of 511 files.")]
    [InlineData("")]
    public void TidyDiagnostic_ForALineThatIsNotAProblem_IsNull(string line)
    {
        DotNetCli.TidyDiagnostic(line, "/work/repo").Should().BeNull();
    }

    private sealed class ListSink : ILogEventSink
    {
        public List<(LogEventLevel Level, string Message)> Events { get; } = [];

        public void Emit(LogEvent logEvent) => this.Events.Add((logEvent.Level, logEvent.RenderMessage(CultureInfo.InvariantCulture)));
    }
}
