# Agent Instructions: Nuke.Playbook

Nuke.Playbook is a file-based build workflow library on top of [Nuke](https://nuke.build). A `build.toml` beside each deployable thing describes it, and Playbook versions, builds, tests, packages, publishes and deploys only what changed. This repository is the library itself and it builds itself with Playbook. Users' guides are in `README.md` and `docs/`.

## Read first

How we work (reply style, autonomy, git scope, .NET workflow, C# and testing standards) lives in Engram, a sibling checkout at `../engram`. Do not duplicate it here.

1. `../engram/standards/workflow/agent-working-agreement.md`
2. `../engram/AGENTS.md`, then for planning non-trivial work `../engram/projects/nuke-playbook.md` and the design docs in `../engram/projects/nuke-playbook/`. They are the source of truth for the DI, plugin, CLI and filesystem architecture. Decisions and progress go back into Engram.
3. For C# work: `../engram/standards/coding/csharp.md`, `testing.md` and `architecture.md`.

If Engram is missing or out of date, say so before planning.

## Layout

```text
src/Nuke.Playbook/          core: boot, DI, versioning, meta files, release workflow
src/Nuke.Playbook.<Name>/   plugins: DotNet, DotNet.EntityFramework, Docker, Paket, Nuget, Sql, SqlServer, Postgres, Octopus
src/Nuke.Playbook.Generators/   source generator that registers the plugins a build implements
src/Dotnet.Base.*, Grate.Base/  base image projects
tests/                      one test project per library, plus Plugins.Tests, EndToEnd.Tests and TestHelpers
workshop/                   sample repositories used by the end-to-end and build tests
build/                      this repository's own Nuke build (MyBuild.cs lists the plugins and workflows)
docs/                       user documentation; docs/development.md covers layout, tests and conventions
```

Targets are thin: they resolve one `I<Plugin>Service` from the SimpleInjector container and call it. Every external tool is behind an interface (`IGitClient`, `IDotNetCli`, `IDockerCli`, `IFileSystem` and so on), with fakes in `tests/Nuke.Playbook.TestHelpers`.

## Building and testing here

- Needs the SDK in `global.json` and Docker (SQL, registry and NuGet feed tests fail rather than skip without it).
- Dependencies are managed with Paket (`paket.dependencies`, groups `external` and `quality`), not by editing `PackageReference` versions in csproj files. A few packages must be a plain `<PackageReference>` because of Paket limitations (Nuke.Common is the first, here and in any repo that uses Playbook). The list lives in `../engram/tools/nuke-playbook.md`; when a new one is needed, add it there.
- Prefer Rider's MCP tools to build and restore. Lint with `nuke QuickLint`. Will runs the tests in Rider. You may fall back to the CLI commands in `docs/development.md` (`nuke QuickBuild`, `dotnet build`), but keep them faithful to how Playbook builds this repo (Release configuration, warnings as errors, the same flags) so the result matches CI.
- Warnings are errors. `.editorconfig` and `BannedSymbols.txt` are enforced by the build.

## Repo-specific rules

- Do not regenerate the GitHub Actions workflows with `nuke --generate-configuration`. They carry manual edits (`AutoGenerate = false`). Hand-edit `.github/workflows/*.yml` and diff against git. Reasons in `../engram/tools/nuke-playbook.md`.
- Core types and extension members that plugin libraries use are public API, including their unused members. Everything else is internal unless something outside the assembly needs it.
- `InternalsVisibleTo` goes only to test projects that test that library: its own unit-test project and, where necessary, the shared test helpers and the end-to-end project (see `../engram/standards/coding/csharp.md`).
- `docs/` and `README.md` are user-facing. Edit them only when asked; design notes go in Engram.
- Plugin libraries are never referenced from core `Nuke.Playbook`.

## Status

Branch `work/initial`. The remote is `void-whiskers/Nuke.Playbook`. Current status and open work are tracked in Engram (`../engram/projects/nuke-playbook.md` and its milestone), not here.
