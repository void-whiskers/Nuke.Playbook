# Configuration

Playbook reads its settings as Nuke parameters. Each can be given any of three ways, strongest first:

1. the command line, `--DockerRegistry ghcr.io/my-org`
2. an environment variable, `NUKE_DOCKERREGISTRY=ghcr.io/my-org` (`NUKE_` plus the parameter name)
3. `.nuke/parameters.json`, `"DockerRegistry": "ghcr.io/my-org"`

Names are not case-sensitive. Put secrets in environment variables or your CI's secret store, not in `parameters.json`.

A plugin whose settings are required (in CI, or locally when you switch it on, or when a local build finds docker) fails the build **before any work is done** with a message naming what is missing, for example
`Docker Registry is required when running in CI or with --localDockerPush`.

## Local switches

A local build changes nothing outside your machine unless you opt in. Each of these is a boolean flag, off by default (docker image builds are the exception, see below):

| Flag | Turns on | Needs |
|---|---|---|
| `--localDockerPush` | Building and pushing images | `DockerRegistry`, `DockerOrg`, `DockerUsername`, `DockerToken` |
| `--localNugetPush` | Pushing packages to the feed | `NugetFeed`, `NugetToken` |
| `--localOctopus` | Creating Octopus releases and deployments | `OctopusUrl`, `OctopusToken` |
| `--localDockerScan` | Scanning the docker images the build makes for vulnerabilities (only for a build that has a scanner, such as `IGrypeScanning`; CI always scans) | Docker, and the scanner image, which is pulled the first time |
| `--localSbom` | Making software bills of materials, on whatever branch you are on (only for builds that ask for them with `WithSbom`; in CI they are made for release candidates, and by a release whose candidate pushed no bills of materials package). The package is packed but not pushed unless `--localNugetPush` (or `--localOctopus` with Octopus) is also given | `docker` for the image bills, and the registry login for images this build did not change |

Without a flag, the matching targets are skipped, and nothing reads the matching settings. A component that needs Docker (an executable, a database) is still planned, but its image is only
named with the registry and org when a Docker target runs, so a local lint or compile on a machine without docker needs no registry.

### Image scanning

`DockerScanFailOn` (`none`, `negligible`, `low`, `medium`, `high` or `critical`, env `NUKE_DOCKERSCANFAILON`) is the least serious vulnerability, found in an image, that fails the build. Without it a critical vulnerability does, so adding a scanner can break a build
that has one in an image: `none` only reports what is found, and a lower severity is stricter. Only a vulnerability that has a fix fails the build (the scan says "no fix yet" for the others, which
are reported and nothing more), since a build cannot do anything about the rest. Whatever is found is in the pull request comment and in a check for each image, which is green when nothing was found, grey (with a warning in its title) when
something was but it did not fail the build, and red when it did.

### Docker

Docker has no local flag of its own. A local build looks for docker (`docker version` has to answer) and, when it finds it, builds the images that changed. It never pushes them: that needs `--localDockerPush`.

- **Docker found, no registry:** the build fails before any work is done, because the images need `DockerRegistry` and `DockerOrg` to be named. Set them (any value will do for a local build), or run on a machine without docker.
- **Docker not found:** the build logs a warning, skips the docker targets and carries on. This includes `--localDockerPush`.
- **Skipping the image build:** docker targets are ordinary Nuke targets, so `--skip DockerBuildBaseImages DockerBuildAppImages` leaves them out of a run.
- **In CI:** docker is a requirement. A docker target that has images to work on fails with "Docker is required to build and publish images on a build server" when the runner has no docker. A build with no images does not need docker.

In CI these switches are not needed: the plugins are on and their settings are required.

## Other flags

| Parameter | Meaning |
|---|---|
| `--LintFix` | Apply `dotnet format` fixes during a local build instead of failing on them. Ignored in CI |
| `--noVerify` | Skip the SQL deployment verification (local builds) |
| `--keepFiles` | Leave generated files in place at the end of a local build instead of resetting them |
| `--CleanTest` | Delete the temporary test directories after tests. Default `true` |
| `--Configuration` | Build configuration. Default `Debug` locally and `Release` in CI |

## Docker

| Parameter | Env var | Meaning |
|---|---|---|
| `DockerRegistry` | `NUKE_DOCKERREGISTRY` | Registry and path to push to, lowercase, for example `ghcr.io/my-org` (a leading `https://` is removed) |
| `DockerOrg` | `NUKE_DOCKERORG` | Organisation name used in image labels |
| `DockerUsername` | `NUKE_DOCKERUSERNAME` | User to log in with; needs to be able to read the org |
| `DockerToken` | `NUKE_DOCKERTOKEN` | Token to log in with (secret) |
| `DockerTags` | `NUKE_DOCKERTAGS` | Extra tags for every pushed image, candidates and releases, comma separated. Local builds also add `desk` |

## NuGet

| Parameter | Env var | Meaning |
|---|---|---|
| `NugetFeed` | `NUKE_NUGETFEED` | Feed URL packages are pushed to and promoted from |
| `NugetToken` | `NUKE_NUGETTOKEN` | Token for the feed (secret) |
| `SbomFeed` | `NUKE_SBOMFEED` | Feed URL the software bills of materials package is pushed to and promoted from. Required in CI (or with `--localNugetPush`) only when `WithSbom(...)` is used and the build has no Octopus plugin, which takes the package itself |
| `SbomToken` | `NUKE_SBOMTOKEN` | Token for that feed (secret) |

A missing feed or token does not fail the build; pushing and promotion say so and are skipped.

## Octopus

| Parameter | Env var | Meaning |
|---|---|---|
| `OctopusUrl` | `NUKE_OCTOPUSURL` | The server URL |
| `OctopusToken` | `NUKE_OCTOPUSTOKEN` | A service account API key (secret) |

## SQL

| Parameter | Env var | Meaning |
|---|---|---|
| `SqlPostgresImage` | `NUKE_SQL_POSTGRESIMAGE` | Image for the PostgreSQL verification container |
| `SqlMsSqlImage` | `NUKE_SQL_MSSQLIMAGE` | Image for the SQL Server verification container |

SQL verification starts containers, so Docker must be running wherever it is verified.

## In GitHub Actions

The generated workflows pass these in. Set them in the repository:

| Where | Name | Used for |
|---|---|---|
| Environment secret (`release`) | `REPO_TOKEN` (as `NUKE_REPOTOKEN`) | A token that may change the default branch and retarget pull requests. Required in CI by the release workflows |
| Secret | `NUKE_OCTOPUSTOKEN` | Octopus API key |
| Variable | `NUKE_DOCKERREGISTRY`, `NUKE_DOCKERORG` | Registry and organisation |
| Variable | `NUKE_NUGETFEED` | Feed URL |
| Variable | `NUKE_OCTOPUSURL` | Octopus server |

`GITHUB_TOKEN` is used as the Docker and NuGet token and `github.actor` as the Docker username when pushing to GitHub's registries. The workflows need `contents: write`, `packages: write` and
`pull-requests: write`; see the attributes on the build class.

Workflow files are generated from the attributes on your build class. Generating them again overwrites hand edits, so Playbook's own repository sets `AutoGenerate = false` and edits the files directly.
