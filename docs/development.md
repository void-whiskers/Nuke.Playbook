# Developing Nuke.Playbook

## Layout

```text
src/
  Nuke.Playbook/                    core: boot, DI, versioning, meta files, release workflow
  Nuke.Playbook.{DotNet,Docker,Paket,Nuget,Sql,SqlServer,Postgres,Octopus}/   plugins
  Nuke.Playbook.DotNet.EntityFramework/
  Nuke.Playbook.Generators/         source generator that registers the plugins a build implements
tests/
  Nuke.Playbook.Tests/              core unit tests
  Nuke.Playbook.<Plugin>.Tests/     one test project per plugin
  Nuke.Playbook.Plugins.Tests/      cross-plugin meta file tests
  Nuke.Playbook.EndToEnd.Tests/     whole builds, run in-process
  Nuke.Playbook.TestHelpers/        fakes, the meta harness, fixtures
workshop/                           sample repositories (Console app, databases, ...)
build/                              this repository's own Nuke build
```

## Building and testing

Needs the .NET SDK in `global.json` and Docker (for the SQL, registry and NuGet feed tests, which fail rather than skip when Docker is missing).

```bash
dotnet tool restore && dotnet paket restore   # dependencies come from paket.dependencies, in groups
nuke QuickBuild                               # the repository builds itself with Playbook
dotnet test Nuke.Playbook.sln                 # run the tests
```

The repository builds itself, so before pushing run the build the way CI will. Local builds build images when docker is found, so if your change touches an image, a database (which is built and verified as an image) or
anything that publishes, run `nuke QuickBuild` with docker running so the images are really built and the databases really verified.

The build runs with warnings as errors, so build the way it does before pushing, and lint with the build itself:

```bash
dotnet build Nuke.Playbook.sln -c Release --no-restore -p:TreatWarningsAsErrors=true --warnaserror
nuke QuickLint                                # whitespace and style over every generated solution; add --lint-fix to apply the fixes
```

## How the code is structured

- **One DI container** (SimpleInjector), built at boot. Plugins register their services in `IPlaybookPlugin<T>.Register`; Nuke targets are thin and resolve one service each (`ExecutesFromDi<I...Service>`).
- **Every external tool is behind an interface**: `IGitClient`, `IGithubClient`, `IDotNetCli`, `IDockerCli`, `IPaketCli`, `INugetPushCli`, `IEntityFrameworkCli`, `IOctopusClient`. The real implementation is as
  thin as possible; tests use fakes. Files go through `IFileSystem`.
- **Plugins turn meta files into actions** in an `IBuildComponent.CreateActions`: read the table into a small model, validate with `context.Require(...)`, then build the actions. Components that need docker
  images use `IDockerImageResolver`.
- **Versioning** is applied afterwards by each plugin's `IVersionActions` (a changed project version dependants; a changed base image versions the images built on it).

## Tests

| Level | Where | What it uses |
|---|---|---|
| Unit | `*.Tests` | NSubstitute for foreign interfaces, hand-written fakes for our own seams |
| Meta file | `MetaHarness` | an in-memory repository from embedded fixtures, run through the real discovery and the plugins' components |
| Contract | each plugin's `*.Tests/Cli` | every CLI wrapper against the real tool: `git` (a temporary repository and bare remote), `dotnet`, `paket`, `dotnet nuget push` (a folder feed), `dotnet ef` (a Postgres container) and docker (a throwaway registry and builder); the `GithubClient` over a substituted Octokit |
| End to end | `Nuke.Playbook.EndToEnd.Tests` | a whole build run in-process on a temporary repository, with fake CLIs, git and GitHub; real containers for the NuGet feed, registry and databases |

Test names state the behaviour. Use the existing fakes in `Nuke.Playbook.TestHelpers` before writing a new one. The contract and end-to-end tests that use containers pull images the first time they run, and fail when
Docker is missing.

### End-to-end builds

An end-to-end test runs a real Nuke build in the test process. A few things are worth knowing before writing one:

- Every build class derives from `Wargame` and says what it is: `Wargame(WarGameType.Server)` is a build server's run, `Wargame(WarGameType.Local)` a developer's. The targets that only run in CI ask Nuke's own host, which
  is a terminal in a test, so without this they would be skipped and the build would still pass. A server fixture is given the parameters a workflow sets (`DockerRegistry`, `DockerOrg`, `DockerUsername`,
  `DockerToken`); a local one is given none. `E2EFixture.WithParameter` and `WithoutParameter` change them.
- `PackageScenario` is a repository with one library at a released version (`WithSecondLibrary` adds another). Its `PushBuild`, `PullRequestBuild` and workflow helpers set the branch and CI host for the next build, so a
  release can be driven one build at a time against the git and GitHub state the builds before left behind.
- The harness resets what Nuke keeps for the life of a process (parameter values, the command line, the log behind the end-of-build summary) before each run, and forwards the environment's success state and final
  message to the running build as a real build does.
- Builds share Nuke and the DI container's process-wide state, so the tests live in one xunit collection and run one at a time.

## Conventions the build enforces

- `.editorconfig` at the root: `this.`/`base.` qualification, `_camelCase` private fields, file-scoped namespaces, usings outside the namespace, 240 columns. Line endings are LF except
  for `*.sln`, `*.cmd`, `*.bat`, `*.sql` and `*.scriban` (see `.gitattributes`).
- Analysers (Paket group `quality`): Meziantou (strings and culture, one type per file, method length of 60 lines), the VS Threading rules (`Async` suffix, no blocking on tasks), and BannedApiAnalyzers
  (`BannedSymbols.txt`: use `IFileSystem` not `System.IO.File`, a CLI seam not `Process`, no `Console`, `DateTime.Now`, `Thread.Sleep`). A suppression is a `SuppressMessage` with a justification; a
  long method carries a `TODO` pointing at the tracking issue.
- Typed exceptions (`BuildConfigurationException`, `ReleaseWorkflowException`), never `throw new Exception`.
- Nullable reference types are on; a `!` has a reason.
- Types are internal unless something outside the assembly needs them; `InternalsVisibleTo` goes only to a library's own test project.

## Adding a plugin

1. A library `Nuke.Playbook.<Name>` with an interface deriving the layers it needs and `IPlaybookPlugin<I<Name>>`, whose `Register` adds its settings, service, CLI seam and component.
2. An `IBuildComponent` for its meta tables (and `IVersionActions` / `IValidateActions` if it affects other components).
3. An `I<Name>Service` that the targets call.
4. A test project with meta tests, service tests with fakes, and an end-to-end scenario.
5. Document its tables in [Meta files](meta-files.md) and its targets in [Plugins](plugins.md).
