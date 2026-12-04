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

The three Setup steps are skipped by the promote workflow and by the versioning pull request, which build nothing.
| `DotNetPublish` | Publishes executables |
| `DotNetUnitTest`, `DotNetIntegrationTest` | Runs tests with coverage and writes reports |
| `DotNetNugetPack`, `DotNetNugetPush`, `DotNetPromote` | Packs libraries; pushes; republishes candidates at the release version |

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
| `DockerBuildBaseImages`, `DockerBuildAppImages` | Build the changed images (CI, or locally when docker is found); application images build on a changed local base |
| `DockerPublishImages` | Pushes (CI, or `--localDockerPush`). Images are pushed with a provenance attestation (source, commit, builder) |
| `DockerScan` | Scans the images the build changed for vulnerabilities, with every scanner the build has (see [Grype](#grype-igrype)). It runs after the images are built and before any is pushed: in CI always, locally with `--localDockerScan`. What is found is reported in the build's output and in the pull request comment, and it fails the build when `DockerScanFailOn` says which severity does |
| `DockerPromote` | Gives a candidate image its release tags in the registry: the release version, the package's `tags`, the `DockerTags`, `latest` and, for a database, `current-schema`. Nothing is rebuilt or pulled, so the release is the candidate's image, attestation included |

## Grype: `IGrype`

A scanner for `DockerScan`, in its own package `Nuke.Playbook.Docker.Grype`. Implement `IGrype` (it includes `IDocker`) on the build to scan the images. Grype runs from its official image, pinned to a version and digest in Playbook, over the
image saved as an archive (the same file the bill of materials is made from), so the docker daemon is never given to it. Its vulnerability database is a large download, kept in the docker volume `nuke-playbook-grype-db` so a machine only
fetches it when it is out of date. Another scanner is another package that adds an `IDockerScanner`.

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
