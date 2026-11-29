using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Nuke.Common.IO;

namespace Nuke.Playbook.Paket.Tests.Cli;

/// <summary>
/// A real, empty paket repository (tool manifest, <c>paket.dependencies</c>, <c>paket.lock</c>), built once when a contract test first asks
/// for it. The paket wrapper runs <c>dotnet paket</c> in the current directory, as a build run from the repository root does, so the
/// tests that use it make the repository the current directory for their duration - see <see cref="PaketRepositoryCollection"/>.
/// </summary>
internal static class PaketRepository
{
    private static readonly string _root = Directory.CreateTempSubdirectory("playbook paket ").FullName;
    private static readonly Lazy<AbsolutePath> _ready = new(Create);

    static PaketRepository()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(_root, recursive: true);
    }

    /// <summary>The repository, built on first use.</summary>
    public static AbsolutePath Root => _ready.Value;

    private static AbsolutePath Create()
    {
        Directory.CreateDirectory(Path.Combine(_root, ".config"));
        System.IO.File.WriteAllText(
            Path.Combine(_root, ".config", "dotnet-tools.json"),
            "{ \"version\": 1, \"isRoot\": true, \"tools\": { \"paket\": { \"version\": \"10.3.1\", \"commands\": [ \"paket\" ], \"rollForward\": false } } }");
        System.IO.File.WriteAllText(Path.Combine(_root, "paket.dependencies"), "source https://api.nuget.org/v3/index.json\nframework: net10.0\nstorage: none\n");
        Run("tool restore");
        Run("paket install");
        return (AbsolutePath)_root;
    }

    /// <summary>Runs <c>dotnet</c> in the repository (or <paramref name="folder"/>) and fails with its output when it does not succeed.</summary>
    public static void Run(string arguments, string? folder = null)
    {
        var log = new StringBuilder();
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo("dotnet", arguments)
            {
                WorkingDirectory = folder ?? _root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            },
        };
        process.OutputDataReceived += (_, e) => log.AppendLine(e.Data);
        process.ErrorDataReceived += (_, e) => log.AppendLine(e.Data);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"dotnet {arguments} failed ({process.ExitCode}): {log}");
        }
    }
}
