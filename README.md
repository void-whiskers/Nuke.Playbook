# Nuke.Playbook

A file-based build workflow for [Nuke](https://nuke.build), built around trunk-style development with a release candidate that is promoted, not rebuilt, into a release.

You describe each deployable thing in your repository with a small `build.toml` next to it. Playbook finds them all, works out which have changed, versions them
independently, and builds, tests, packages, publishes and deploys only what needs it, on GitHub Actions or locally.

It covers:

- **.NET**: libraries, executables, CLI tools, analysers, test projects, with `dotnet format` as a lint step and `dotnet pack` or [Paket](https://fsprojects.github.io/Paket/) for NuGet packages
- **Docker**: base images and application images, pushed to a registry, with local base images resolved inside the repository
- **SQL databases** (SQL Server, PostgreSQL): built as migration images with [Grate](https://github.com/erikbra/grate), then verified against a throwaway container
- **Entity Framework**: code generation from a verified database
- **Octopus Deploy**: build information, releases per project, deployment packages, deployments reported on the pull request
- **Releases**: release candidates, a versioning pull request, tags, GitHub releases with release notes taken from issues, major and hotfix workflows

## A repository at a glance

```text
.
├── build/                      # the Nuke build project: one class listing the plugins you use
├── src/
│   ├── Lib/
│   │   ├── Lib.csproj
│   │   └── build.toml          # [package] contents = 'Library'
│   ├── App/
│   │   ├── App.csproj
│   │   ├── app.dockerfile
│   │   └── build.toml          # [package] contents = 'Executable', [docker], [octopus]
│   └── Db/
│       ├── db.dockerfile
│       └── build.toml          # [package] contents = 'GrateDatabase', [sql], [docker]
├── build.sh / build.ps1        # the Nuke bootstrap scripts (`nuke` runs the same build)
└── .github/workflows/          # build, main, major-release, hotfix
```

A `build.toml` is the only thing a component needs to opt in:

```toml
[package]
contents = 'Library'

[dotnet]
```

## Quick start

1. Install the Nuke global tool (`dotnet tool install Nuke.GlobalTool --global`), create the build project with `nuke :setup` and list the plugins you want. See [Getting started](docs/getting-started.md).
2. Add a `build.toml` beside each project. See [Meta files](docs/meta-files.md).
3. Run `nuke` locally. Nothing is pushed or deployed unless you ask for it with a `--local*` flag. See [Configuration](docs/configuration.md).
4. Add the workflows and set up the repository ([GitHub setup](docs/github-setup.md)). How branches, versions and releases fit together is in [The release flow](docs/release-flow.md).

## Documentation

| Document | What is in it |
|---|---|
| [Getting started](docs/getting-started.md) | The build project, which packages to reference, the workflows, first run |
| [Meta files](docs/meta-files.md) | Every `build.toml` table and key, with examples for each kind of component |
| [GitHub setup](docs/github-setup.md) | The repository settings, secrets, environment and rulesets the release flow needs, using this repository as the example |
| [The release flow](docs/release-flow.md) | Branches, version numbers, release candidates, promotion, hotfixes, major releases, release notes |
| [Configuration](docs/configuration.md) | Parameters, environment variables, secrets, and the `--local*` flags |
| [Plugins](docs/plugins.md) | What each plugin adds: its interface, targets and requirements |
| [Azure DevOps](docs/azure-devops.md) | What the release flow does not do on Azure DevOps, and what to do by hand |
| [Developing Nuke.Playbook](docs/development.md) | Repository layout, building, the test suites, conventions |

## Contributing

Bug reports, ideas and pull requests are welcome: see [Contributing](CONTRIBUTING.md). Report security problems privately, as [SECURITY.md](SECURITY.md) describes. Everyone taking part
follows the [code of conduct](CODE_OF_CONDUCT.md).

## Status

Under active development. GitHub Actions is the supported CI host; Azure DevOps builds run but several release features are not implemented, and are not planned soon
(see [Azure DevOps](docs/azure-devops.md)).
