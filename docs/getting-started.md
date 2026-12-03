# Getting started

## 1. The build project

Install the Nuke global tool, so `nuke` runs the build in any repository:

```bash
dotnet tool install Nuke.GlobalTool --global
```

Then, in your repository, make a new Nuke build with `nuke :setup`. It creates the `build/` project, the `.nuke/` folder and the `build.sh` / `build.ps1` bootstrap scripts; `nuke` and `./build.sh` run the same build.

Add a reference to the `Nuke.Playbook` package, and the packages of the plugins you want, to the build project:

```xml
<PackageReference Include="Nuke.Playbook" Version="..." />
<PackageReference Include="Nuke.Playbook.DotNet" Version="..." />
```

Use a `PackageReference` on the build project itself (not Paket), even if the rest of your repository uses Paket. The `Nuke.Playbook.Generators` source generator
(see below) comes in with `Nuke.Playbook`, so it needs no reference of its own.

If you ask for software bills of materials (see [Software bills of materials](release-flow.md#software-bills-of-materials)), also add the `CycloneDX` tool to the tool manifest the same way (`dotnet tool install CycloneDX`). The images' bills are made by the official Syft image, run with docker, so there is nothing to install for those.

If you use the Entity Framework plugin to scaffold contexts, also add the `dotnet-ef` tool to your repository's tool manifest (`.config/dotnet-tools.json`), at the version you want to scaffold with, and restore it with `dotnet tool restore` (the `build.sh` and `build.ps1` scripts already do this before every build):

```json
"dotnet-ef": {
  "version": "10.0.10",
  "commands": ["dotnet-ef"],
  "rollForward": false
}
```

Then convert the build definition to Playbook: replace the generated build class with one that derives from `Playbook` and lists the plugin interfaces you want. A plugin is active only if the build class
implements its interface.

```csharp
using Nuke.Playbook;
using Nuke.Playbook.Docker;
using Nuke.Playbook.DotNet;
using Nuke.Playbook.Internal;
using Nuke.Playbook.Octopus;
using Nuke.Playbook.Paket;
using Nuke.Playbook.SqlServer;

namespace _build;

partial class MyBuild : Playbook, IDotNet, IDocker, IPaket, ISqlServer, IOctopusDeployment
{
    public static int Main() => Build
        .For("My Product")      // shown in the console banner
        .WithArt<MyArt>()       // optional: your own ASCII art, derive from ArtGallery (see Plugins)
        .WithSbom("My.Product.sbom") // optional: a CycloneDX software bill of materials for everything a release makes, in a package of this name
        .Run<MyBuild>();
}
```

The class must be `partial`: the `Nuke.Playbook.Generators` source generator, which comes with the `Nuke.Playbook` package, adds the registration code for the plugins you implemented.

Which interfaces to implement:

| Interface | Use it for |
|---|---|
| `IDotNet` | Any .NET project. Brings in Paket, NuGet and Docker support |
| `IPaket` | Paket-packed NuGet packages and `PaketFile` packages |
| `IDocker` | Docker images, registry login and push |
| `ISqlServer`, `IPostgres` | SQL database components for that engine (each also brings in `ISql`) |
| `IEntityFramework` | Entity Framework context generation from a verified database |
| `IOctopusDeployment` | Octopus Deploy releases and deployments |

See [Plugins](plugins.md) for what each one adds.

## 2. Describe your components

Add a `build.toml` beside each project you want built. See [Meta files](meta-files.md). A repository with no `build.toml` files builds nothing.

## 3. Parameters for local builds

Nuke reads parameters from `.nuke/parameters.json`, the command line (`--DockerRegistry ...`) and `NUKE_*` environment variables, in that order of precedence. A typical local file:

```json
{
  "$schema": "build.schema.json",
  "Solution": "My.Product.sln",
  "DockerRegistry": "ghcr.io/my-org",
  "DockerOrg": "my-org",
  "NugetFeed": "https://nuget.pkg.github.com/my-org/index.json",
  "LintFix": true
}
```

Secrets (tokens) belong in environment variables or your secret store, never in this file. The full list is in [Configuration](configuration.md).

## 4. First local run

```bash
nuke
```

A local build compiles, tests, packs and (for databases) verifies what changed against your default branch, and prints what it intends to do. It does **not** push images or
packages or touch Octopus unless you pass `--localDockerPush`, `--localNugetPush` or `--localOctopus`. Docker images are built when docker is found on your machine, which needs a registry and org configured ([Configuration](configuration.md#docker)).

Useful switches while getting going: `--plan` (Nuke's target graph), `--LintFix` (apply `dotnet format` fixes instead of failing), `--keepFiles` (keep generated files), `--noVerify`
(skip SQL deployment verification).

## 5. Workflows

Four workflows drive a repository through its life. They are ordinary Nuke-generated GitHub Actions files; the attributes live on your build class.

| Workflow | Trigger | Runs |
|---|---|---|
| `build` | Pushes to `feat/**` and `develop`; pull requests into `release-*`, `main`, `master`, `develop` | `./build.sh` |
| `main` | Push to `main` or `master` (a release was merged) | `./build.sh Promote` |
| `major-release` | Manual, from `main` or `master` | `./build.sh ReleaseMajor` |
| `hotfix` | Manual, from `main` or `master` | `./build.sh ReleaseHotFix` |

The two manual workflows (`major-release` and `hotfix`) run on whichever branch you pick when you start them, and GitHub offers the default branch first, which is a release branch. A `workflow_dispatch`
trigger cannot be limited to certain branches, so each workflow starts with a step that fails with "This workflow has to be run from main or master" unless it was started from one of those. Pick `main`
or `master` under "Use workflow from" in the Actions tab, or run `gh workflow run major-release.yml --ref main`.

Each needs the repository secrets and variables listed in [Configuration](configuration.md#in-github-actions), and a `NUKE_REPOTOKEN` personal access token with permission to change
the default branch and retarget pull requests (the release workflows swap the default branch). The branch model behind them is in [The release flow](release-flow.md). The settings and rulesets the repository needs are in [GitHub setup](github-setup.md).
