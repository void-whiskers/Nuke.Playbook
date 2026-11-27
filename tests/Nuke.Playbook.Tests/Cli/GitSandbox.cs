using System.Diagnostics;
using Nuke.Common.IO;

namespace Nuke.Playbook.Tests.Cli;

/// <summary>A real, local git setup for contract tests: a bare "remote" plus a working clone of it with one commit on <c>main</c>. No network involved.</summary>
internal sealed class GitSandbox : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("playbook-git-").FullName;

    public GitSandbox()
    {
        this.RemotePath = (AbsolutePath)Path.Combine(this._root, "remote.git");
        this.WorkPath = (AbsolutePath)Path.Combine(this._root, "work");
        Directory.CreateDirectory(this.RemotePath);
        Directory.CreateDirectory(this.WorkPath);

        RunGit(this.RemotePath, "init --bare -b main");
        this.Git("init -b main");
        this.Git("config user.name Tester");
        this.Git("config user.email tester@example.com");
        this.Git("config commit.gpgsign false");
        this.Git("config tag.gpgsign false");
        this.Git($"remote add origin \"{this.RemotePath}\"");
        this.Commit("README.md", "first");
        this.Git("push -u origin main");
    }

    public AbsolutePath RemotePath { get; }

    public AbsolutePath WorkPath { get; }

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(this._root, "*", SearchOption.AllDirectories))
        {
            System.IO.File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(this._root, recursive: true);
    }

    /// <summary>Runs git in the working clone and returns its trimmed standard output.</summary>
    public string Git(string arguments) => RunGit(this.WorkPath, arguments);

    /// <summary>Runs git against the bare remote and returns its trimmed standard output.</summary>
    public string RemoteGit(string arguments) => RunGit(this.RemotePath, arguments);

    /// <summary>Writes a file and commits it with <paramref name="message"/>, returning the new commit.</summary>
    public string Commit(string file, string message)
    {
        var full = Path.Combine(this.WorkPath, file);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        System.IO.File.AppendAllText(full, message + "\n");
        this.Git($"add \"{file}\"");
        this.Git($"commit -m \"{message}\"");
        return this.Git("rev-parse HEAD");
    }

    /// <summary>Commits and pushes to <c>main</c> from a second clone, as another contributor would.</summary>
    public void PushFromAnotherClone(string file, string message)
    {
        var other = Path.Combine(this._root, "other");
        RunGit(this._root, $"clone \"{this.RemotePath}\" other");
        RunGit(other, "config user.name Other");
        RunGit(other, "config user.email other@example.com");
        RunGit(other, "config commit.gpgsign false");
        System.IO.File.WriteAllText(Path.Combine(other, file), message);
        RunGit(other, $"add \"{file}\"");
        RunGit(other, $"commit -m \"{message}\"");
        RunGit(other, "push origin main");
    }

    private static string RunGit(string directory, string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("git", arguments)
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        })!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {arguments} failed in {directory}: {error}");
        }

        return output.Trim();
    }
}
