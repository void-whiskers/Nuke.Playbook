using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Nuke.Common.IO;
using Nuke.Playbook.TestHelpers;

namespace Nuke.Playbook.DotNet.EntityFramework.Tests.Cli;

/// <summary>
/// What a real scaffold needs: a Postgres server (a throwaway docker container with a couple of tables in it) and a project (see
/// <see cref="NewProject"/>) that references the EF design and Npgsql provider packages. The server is started once for the tests that share it. Docker has to be there:
/// without it the fixture fails, and so do the tests.
/// </summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit needs a class fixture to be public")]
public sealed class ScaffoldFixture : IDisposable
{
    public const string Password = "pass word";
    public const string Provider = "Npgsql.EntityFrameworkCore.PostgreSQL";
    private readonly string _container;
    private readonly int _port;

    private readonly string _root = Directory.CreateTempSubdirectory("playbook ef ").FullName;

    public ScaffoldFixture()
    {
        this._container = DockerOutput.ContainerId(Run("docker", $"run -d --rm -e \"POSTGRES_PASSWORD={Password}\" -p 127.0.0.1::5432 postgres:16"));
        try
        {
            var mapping = Run("docker", $"port {this._container} 5432/tcp").Trim().Split('\n')[0];
            this._port = int.Parse(mapping[(mapping.LastIndexOf(':') + 1)..], CultureInfo.InvariantCulture);
            this.WaitUntilReady();
            this.Sql("create table things (id serial primary key, name text not null); create schema other; create table other.stuff (id serial primary key);");
        }
        catch
        {
            this.Dispose();
            throw;
        }
    }

    /// <summary>A connection string to a port nothing listens on.</summary>
    public static string UnreachableConnection => $"Host=127.0.0.1;Port=1;Database=postgres;Username=postgres;Password={Password};Timeout=2";

    public void Dispose()
    {
        Run("docker", $"rm -f {this._container}", ignoreFailure: true);
        Directory.Delete(this._root, recursive: true);
    }

    /// <summary>A new project of its own (a scaffold's output becomes part of the project, so tests must not share one), restored.</summary>
    public AbsolutePath NewProject(string name)
    {
        var project = (AbsolutePath)Path.Combine(this._root, name, $"{name}.csproj");
        Directory.CreateDirectory(project.Parent);
        System.IO.File.WriteAllText(
            project,
            """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <Nullable>enable</Nullable>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="10.0.10" PrivateAssets="all" />
                <PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="10.0.3" />
              </ItemGroup>
            </Project>
            """);
        Run("dotnet", $"restore \"{project}\" -v q");
        return project;
    }

    public string Connection(string database = "postgres") =>
        $"Host=127.0.0.1;Port={this._port};Database={database};Username=postgres;Password={Password}";

    public void Sql(string statements) => Run("docker", $"exec {this._container} psql -U postgres -v ON_ERROR_STOP=1 -c \"{statements}\"");

    private void WaitUntilReady()
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            try
            {
                Run("docker", $"exec {this._container} pg_isready -U postgres -h 127.0.0.1");
                // the server restarts once while it initialises: ready twice in a row means it has settled
                Thread.Sleep(1500);
                Run("docker", $"exec {this._container} pg_isready -U postgres -h 127.0.0.1");
                return;
            }
            catch (InvalidOperationException) when (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(500);
            }
        }
    }

    private static string Run(string tool, string arguments, bool ignoreFailure = false)
    {
        var log = new StringBuilder();
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(tool, arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            },
        };
        process.OutputDataReceived += (_, e) => log.AppendLine(e.Data);
        process.Start();
        var error = new StringBuilder();
        process.ErrorDataReceived += (_, e) => error.AppendLine(e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();
        return process.ExitCode == 0 || ignoreFailure
            ? log.ToString()
            : throw new InvalidOperationException($"'{tool} {arguments}' failed ({process.ExitCode}): {error}{log}");
    }
}
