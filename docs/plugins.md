# Plugins

A plugin is on if your build class implements its interface. Each plugin is its own library under `src/`, adds targets to the Nuke build, and reads its own tables from the
[meta files](meta-files.md). Everything runs through one injected service per plugin, so targets stay thin.

## Core: `Nuke.Playbook`

Always present. Finds the meta files, works out which components changed since the comparison point, calculates versions, runs the other plugins' steps in order and carries out the
release workflow (tags, GitHub releases, branch handover). It also posts a summary comment on pull requests.

A build starts from one of four entry points (`PlaybookTarget`): `FullBuild` (the default: version, build, test, package, publish), `Promote` (turn a release candidate into production packages),
`ReleaseMajor` and `ReleaseHotFix`. Between them the core targets are `Boot`, `Setup` (discover components, versions, change summary, release notes; the plugins prepare the repository here), `Promotion` and `TearDown`
(post pull request results, create tags and releases, reset generated files).

## .NET: `IDotNet`

Compiles, tests, publishes and packs. Brings in Paket, NuGet and Docker.

| Target | Does |
|---|---|
| `DotNetCreateSolutions` | Setup, first: builds temporary solutions of just the changed components |
| `DotNetApplyVersioning` | Setup, second: writes the version into the projects and assembly info |
| `DotNetRestore` | Setup, third: restores the solutions once, so nothing after it restores again |
| `DotNetFormat` | Runs `dotnet format whitespace` and `style` over them (without restoring), failing the build on drift (`--LintFix` applies fixes locally) |
| `DotNetCompile` | Builds |
| `DotNetPublish` | Publishes executables |
| `DotNetUnitTest`, `DotNetIntegrationTest` | Runs tests with coverage and writes reports |
| `DotNetNugetPack`, `DotNetNugetPush`, `DotNetPromote` | Packs libraries; pushes; republishes candidates at the release version |
| `DotNetSbom` | A release candidate (with `WithSbom`) makes the software bill of materials of every package and application in the repository, changed or not (see [Software bills of materials](release-flow.md#software-bills-of-materials)) |
| `DotNetSbomRemake` | A release whose candidate pushed no bills of materials package makes them itself, for every package and application, at the versions the release gives |

The three Setup steps are skipped by the promote workflow and by the versioning pull request, which build nothing. The exception is a release that makes its bills of materials itself: it creates the solutions and restores them, as the bills are made from the restored projects.

A component is also versioned when a project it references changes, and every .NET component using Paket is versioned when `paket.dependencies` or `paket.lock` change.

## Paket: `IPaket`

Packs libraries that have a `[paket]` table, and `PaketFile` packages, using generated template files. Targets `PaketPrepareTemplateFiles`, `PaketPack`, `PaketNugetPush`, `PaketPromote`.

## NuGet

Part of `IPaket` and `IDotNet` (there is no separate switch). Pushes to and promotes from the feed in `NugetFeed`.

## Docker: `IDocker`

Logs in, builds base images then application images, pushes them and promotes candidates to release tags.

| Target | Does |
|---|---|
| `DockerLogin` | Logs in (CI only, and only when there are docker images to build, push or promote; never for the versioning pull request). Fails in CI if docker is not available |
| `DockerBuildBaseImages`, `DockerBuildAppImages` | Build the changed images once, and load them into the local docker (CI, or locally when docker is found); application images build on a changed local base. An image that is going to be pushed (CI, or `--localDockerPush`) is built with a provenance attestation (source, commit, builder) and writes the build cache to the registry |
| `DockerPublishImages` | Pushes (CI, or `--localDockerPush`) the images that were built and loaded, under every tag: they are not built again, so what is pushed is what was checked and scanned, with the attestation it was built with. Needs the images to have been built in the same run, so skipping the build targets while publishing fails |
| `DockerImageChecks` | Looks at the images the build made, one at a time (each is saved with `docker save`, looked at, and its archive removed before the next, so only one is on the disk at once): a release candidate makes the bill of materials of each image, and every scanner the build has scans the ones this build changed (see [Grype](#grype-igrypescanning)): in CI always, locally with `--localDockerScan`. It runs after the images are built and before they are pushed. What a scan finds is counted in the pull request comment (with a link to a check for each image that lists it, and to the run's artifacts, which hold the scanner's full report), and it fails the build on a critical vulnerability that has a fix, or at the severity `DockerScanFailOn` says. The images pushed are these same images, which are not built again |
| `DockerPromote` | Gives a candidate image its release tags in the registry: the release version, the package's `tags`, the `DockerTags`, `latest` and, for a database, `current-schema`. Nothing is rebuilt or pulled, so the release is the candidate's image, attestation included |
| `DockerReleaseChecks` | At promotion, looks at every image in the repository, promoted or not, at its release tag (each is pulled, as promotion only tags it in the registry): every scanner the build has scans it, and its bill of materials is made when the candidate pushed no bills of materials package. The counts go in the GitHub release and each scanner's full report is attached to it. A finding never fails the release, which is merged by then |

### The containerd image store

An image is built once, loaded, checked and then pushed, and its provenance attestation only survives being loaded and pushed when Docker keeps its images in the containerd image store (the default from Docker 29; before that it is a daemon setting, `"features": {"containerd-snapshotter": true}`, which the workflows of this repository switch on). Without it the build warns and the images are pushed without the attestation.

## Grype: `IGrypeScanning`

A scanner for `DockerImageChecks`, in its own package `Nuke.Playbook.Docker.Grype`. Implement `IGrypeScanning` (it includes `IDocker`) on the build to scan the images. Grype runs from its official image, pinned to a version and digest in Playbook, over the
image saved as an archive (the same file the bill of materials is made from), so the docker daemon is never given to it. Its vulnerability database is a large download, kept in a docker volume that is the build's own and
is removed when it ends, so builds that run at once on one docker host do not replace the database under each other. Another scanner is another package that adds an `IDockerScanner`.

The workflow needs `checks: write` for the checks, and keeps the folder `scans` of the build temp folder (`.build_temp/scans`) as an artifact (`actions/upload-artifact`), which holds each scanner's full report. A token that may not write checks only costs the links.

## SQL: `ISqlServer`, `IPostgres` (both build on `ISql`)

Builds each database component as a docker image of migrations, then `SqlDeploymentVerification` starts a container for the engine, applies them and checks the schemas against the meta file.
Add the interface for each engine you use.

## Entity Framework: `IEntityFramework`

`EntityFrameworkScaffold` generates the context and models from a verified database component, and the generated code is re-versioned when the database changes.

## Octopus: `IOctopusDeployment`

| Target | Does |
|---|---|
| `OctopusDeploymentPackagesPush` | Pushes deployment packages |
| `OctopusCreateDeployments` | Pushes build information, creates a release per project in the right channel and starts the automatic deployments |
| `OctopusPromote` | Promotes the release for a released version |
| `OctopusRefreshDeployments` | On the versioning pull request, refreshes the deployment status shown on the pull request |

## Customising the banner

Every build ends with a banner: ASCII art for the kind of build, then the build's title and version (a failed build gets the failure art alone). The art comes from an `IArtGallery`; derive from `ArtGallery`, override the
art you want to change and register it with `.WithArt<MyGallery>()`:

| Build | Art |
|---|---|
| Branch, pull request, release candidate | `AsciiArt` |
| Versioning pull request (release branch into main) | `ReleaseNotesAsciiArt` |
| Release | `ReleaseAsciiArt`, or `HotfixAsciiArt` when the version has a patch number |
| `ReleaseMajor` workflow | `MajorBumpAsciiArt` (the release art unless you give it its own) |
| `ReleaseHotFix` workflow | `HotfixBumpAsciiArt` |
| Any build that failed | `FailureAsciiArt` |
| Anything else | `Unknown` |

The gallery is asked through `Choose(ArtContext)`, which carries the kind of build, whether it succeeded, the date, whether the build is local, the build number and a roll of the dice drawn once per build, so a
gallery can choose differently or add surprises. The default gallery does: now and then the everyday banner, or the failure art, is replaced by one of three extra pieces (override `Surprise` to remove or change them).

## Writing your own plugin

A plugin is an interface deriving from `IPlaybookPlugin<TSelf>` (with a `Register` method that adds its services to the container), an `IBuildComponent` that reads its tables, and an
`I{Plugin}Service`. Use an existing plugin, `Nuke.Playbook.Paket` is the smallest, as the template, and see [Developing](development.md).
