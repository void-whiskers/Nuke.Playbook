using Nuke.Common.Git;
using Nuke.Common.IO;
using Nuke.Common.Tooling;
using Nuke.Common.Tools.Git;
using Nuke.Common.Utilities;
using Serilog;

namespace Nuke.Playbook.Cli.Internal;

internal sealed class GitClient : IGitClient
{
    private readonly AbsolutePath _workingDirectory;

    public GitClient(AbsolutePath workingDirectory)
    {
        this._workingDirectory = workingDirectory;
    }

    public void SetConfig(string key, string value) =>
        GitTasks.Git($"config {key} {value}", workingDirectory: this._workingDirectory, logInvocation: true, logOutput: false);

    public void Fetch(string refSpec) =>
        GitTasks.Git($"fetch origin {refSpec}", workingDirectory: this._workingDirectory, logInvocation: true, logOutput: false);

    public IReadOnlyCollection<string> GetTagsMergedInto(string branch) =>
        GitTasks.Git($"tag --merged origin/{branch}", workingDirectory: this._workingDirectory, logInvocation: true, logOutput: false)
            .Select(o => o.Text)
            .ToArray();

    public IReadOnlyCollection<string> GetTagRefs(string pattern) =>
        GitTasks.Git($"for-each-ref refs/tags/{pattern} --format=%(refname)", workingDirectory: this._workingDirectory, logInvocation: true, logOutput: false)
            .Select(o => o.Text)
            .ToArray();

    public IReadOnlyCollection<string> GetChangedFiles(AbsolutePath repoDir, string range) =>
        RunGit(repoDir, $"diff --name-only {range} --diff-filter=ACMRDTUXB --relative");

    public IReadOnlyCollection<string> GetCommitMessages(AbsolutePath repoDir, string range) =>
        RunGit(repoDir, $"log {range} --format=%B");

    public GitRepository GetRepository(AbsolutePath repoDir) => GitRepository.FromLocalDirectory(repoDir);

    public bool? IsAncestor(string ancestor, string descendant)
    {
        var proc = ProcessTasks.StartProcess(
            toolPath: "git",
            arguments: $"merge-base --is-ancestor {ancestor} {descendant}",
            workingDirectory: this._workingDirectory,
            logInvocation: true,
            logOutput: false);

        proc.AssertWaitForExit();

        // 0: it is, 1: it is not, anything else (128, a ref git does not know): git cannot say
        return proc.ExitCode switch
        {
            0 => true,
            1 => false,
            _ => null,
        };
    }

    public bool RemoteBranchExists(AbsolutePath repoDir, string branch)
    {
        var proc = ProcessTasks.StartProcess(
            toolPath: "git",
            arguments: $"rev-parse --verify --quiet origin/{branch}",
            workingDirectory: repoDir,
            logInvocation: true,
            logOutput: false);

        proc.AssertWaitForExit();
        return proc.ExitCode == 0;
    }

    public IReadOnlyCollection<string> GetRemoteBranches(string pattern) =>
        GitTasks.Git($"ls-remote --heads origin {pattern}", workingDirectory: this._workingDirectory, logInvocation: true, logOutput: false)
            .Select(o => o.Text.Split('\t').Last().TrimStart("refs/heads/"))
            .ToArray();

    public string? GetTagMessage(string tag)
    {
        var lines = GitTasks
            .Git($"for-each-ref refs/tags/{tag} --format=%(contents)", workingDirectory: this._workingDirectory, logInvocation: true, logOutput: false)
            .Select(o => o.Text)
            .ToArray();

        return lines.Length > 0 ? string.Join(Environment.NewLine, lines).TrimEnd() : null;
    }

    public string GetCurrentCommit() =>
        GitTasks.Git("rev-parse HEAD", workingDirectory: this._workingDirectory, logInvocation: false, logOutput: false).Single().Text;

    public IReadOnlyCollection<GitCommit> GetCommits(string range) =>
        GitTasks.Git($"--no-pager log {range} --pretty=format:\"%H|%s\"", workingDirectory: this._workingDirectory, logInvocation: false, logOutput: false)
            .Select(o => o.Text.Split('|', 2))
            .Where(parts => parts.Length == 2)
            .Select(parts => new GitCommit(parts[0], parts[1]))
            .ToArray();

    // The message is given to git as a file, not as an argument: an argument can be at most 128 KiB on Linux (and the whole command line 32 KiB on Windows), and the
    // messages of the tags are JSON that grows with what a build made (components, Octopus releases, scans). The message is kept exactly as it is, line for line.
    public void CreateTag(string name, string message, string? target = null)
    {
        var file = (AbsolutePath)System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"nuke-playbook-tag-{Guid.NewGuid():N}.txt");
        file.WriteAllText(message);
        try
        {
            if (target is null)
            {
                GitTasks.Git($"tag -fa {name} --cleanup=verbatim -F {file}", workingDirectory: this._workingDirectory, logInvocation: false, logOutput: false);
            }
            else
            {
                GitTasks.Git($"tag -fa {name} {target} --cleanup=verbatim -F {file}", workingDirectory: this._workingDirectory, logInvocation: false, logOutput: false);
            }
        }
        finally
        {
            file.DeleteFile();
        }
    }

    public void Push(string refSpec, bool force = false)
    {
        if (force)
        {
            GitTasks.Git($"push --force origin {refSpec}", workingDirectory: this._workingDirectory, logInvocation: true, logOutput: true);
        }
        else
        {
            GitTasks.Git($"push origin {refSpec}", workingDirectory: this._workingDirectory, logInvocation: true, logOutput: true);
        }
    }

    public string? GetRemoteTagTarget(string tag)
    {
        // a lightweight tag is listed with its commit; an annotated tag is listed with the tag object, and again as `^{}` with the commit it points at
        var lines = GitTasks
            .Git($"ls-remote origin refs/tags/{tag} refs/tags/{tag}^{{}}", workingDirectory: this._workingDirectory, logInvocation: true, logOutput: false)
            .Select(o => o.Text)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToArray();

        var line = lines.FirstOrDefault(l => l.EndsWith("^{}", StringComparison.Ordinal)) ?? lines.FirstOrDefault();
        return line?.Split('\t', ' ')[0];
    }

    public bool RemoteRefExists(string name) =>
        GitTasks
            .Git($"ls-remote origin refs/heads/{name} refs/tags/{name}", workingDirectory: this._workingDirectory, logInvocation: true, logOutput: false)
            .Any(o => !string.IsNullOrWhiteSpace(o.Text));

    public void DeleteRemoteRef(string name)
    {
        if (!this.RemoteRefExists(name))
        {
            Log.Debug("{name} is not on origin, so there is nothing to delete", name);
            return;
        }

        GitTasks.Git($"push origin --delete {name}", workingDirectory: this._workingDirectory, logInvocation: true, logOutput: true);
    }

    // git diff/log need custom exit-code handling GitTasks.Git doesn't support (0=no output,
    // 1=has output, >1=error) - raw ProcessTasks, same as before this was extracted.
    private static IReadOnlyList<string> RunGit(AbsolutePath repoDir, string args)
    {
        var proc = ProcessTasks.StartProcess(
            toolPath: "git",
            arguments: args,
            workingDirectory: repoDir,
            logInvocation: true,
            logOutput: false,
            environmentVariables: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["GIT_PAGER"] = "", // hard-disable any pager
            });

        proc.WaitForExit();

        // 0=no output/success, 1=has output (diff), >1=error
        if (proc.ExitCode > 1)
            throw new InvalidOperationException($"git {args} failed: {string.Join(Environment.NewLine, proc.Output)}");

        // capture only STDOUT lines
        return proc.Output
            .Where(o => o.Type == OutputType.Std && !string.IsNullOrWhiteSpace(o.Text))
            .Select(o => o.Text.Trim())
            .ToList();
    }
}
