# Meta files (`build.toml`)

A `build.toml` marks a folder as one **component**. The component's name is the folder name; it is versioned and released on its own. Playbook discovers every `build.toml` in the repository,
and each plugin reads the tables it owns. Keys are case-sensitive; values for `contents` and `dialect` are not.

A meta file nothing recognises fails the build and names the file, the tables it has and its `contents`. A meta file with errors stops the build after listing every error in every file.

## `[package]`

What kind of thing this is. Every component has one.

| Key | Type | Meaning |
|---|---|---|
| `contents` | string | The kind of package. See the tables below. |
| `deploymentPackage` | bool | Also produce a deployment package for Octopus (needs `[octopus]`, and `[dotnet]` or `[sql]`) |
| `deploymentFiles` | string list | Extra files to put in the deployment package. See [Octopus](#octopus) |

Values of `contents` by plugin:

| Plugin | `contents` | What it is |
|---|---|---|
| .NET | `Library` | Compiled, versioned, packed as a NuGet package |
| .NET | `Executable` | Compiled, published, built into a docker application image (needs `[docker]`) |
| .NET | `Assembly` | Compiled and versioned, never packed (referenced by something that is) |
| .NET | `CliTool` | Packed with `dotnet pack` as a tool |
| .NET | `Analyser` | Packed with `dotnet pack` as its own package |
| .NET | `UnitTest`, `IntegrationTest` | Compiled (never versioned) and run |
| Docker | `BaseImage` | One or more images other images are built on |
| Docker | `Application` | An application image |
| Paket | `PaketFile` | A NuGet package made from files, with no project |
| SQL | `GrateDatabase` | A database built, migrated and verified as a docker image (needs `[sql]` and `[docker]`) |

## `[dotnet]`

Required for everything .NET. A project file named `<folder>.csproj` (or `.fsproj`, `.vbproj`) must sit next to the `build.toml`.

| Key | Needed for | Meaning |
|---|---|---|
| `targetFramework` | `Executable`, and `[ef]` | The framework folder the publish output lands in |
| `selfContained` | `Executable` | `true` or `false` |
| `runtime` | `Executable` with `selfContained = true` | Runtime identifier, for example `linux-x64` |

```toml
[package]
contents = 'Library'

[dotnet]
```

```toml
[package]
contents = 'Executable'

[dotnet]
selfContained = false
targetFramework = 'net10.0'

[docker]
localBaseImage = 'dotnet'
tags = ['stable']
```

A **test project** may add `[coverage]` to filter what coverage is collected over:

```toml
[package]
contents = 'UnitTest'

[dotnet]

[coverage]
includes = ['[Lib]*']
excludes = ['[Lib]*.Generated']
```

The filters of every test project in a run are combined. Each test project's own assembly is always excluded, so the tests never appear in the coverage they produce; a shared test library that is not itself a
test project (fakes and harnesses) needs an `excludes` entry of its own.

### Libraries and Paket

A `Library` is packed with `dotnet pack` unless the file also has a `[paket]` table, in which case it is packed with Paket. `CliTool` and `Analyser` cannot be packed with Paket and
reject a `[paket]` table; set their pack properties in the project file.

## `[paket]`

| Key | Meaning |
|---|---|
| `description`, `author` | Required for `PaketFile`. The first one missing is reported |
| `files` | Files to include, in Paket's `source ==> target` form |
| `dependencies` | Package dependencies |
| `options` | Extra options passed to `paket pack` |

```toml
[package]
contents = 'PaketFile'

[paket]
description = 'Shared tooling'
author = 'Platform team'
files = ['bin/*.dll ==> lib']
dependencies = ['Newtonsoft.Json']
```

## `[docker]`

Settings for the images built from the `*.dockerfile` files in the component folder. Each dockerfile becomes one image, named after the file without its extension
(a file called just `.dockerfile` takes the component's name). A `BaseImage` makes one image per dockerfile; an `Application`, an `Executable` or a database must have exactly one.

| Key | Meaning |
|---|---|
| `tags` | Extra tags a release gets when it is promoted, in addition to its version and `latest` (and `current-schema` for a database). Release candidates are only tagged with their version |
| `labels` | Extra labels, `name=value` |
| `buildArgs` | Build arguments, `name=value` |
| `localBaseImage` | The name of a `BaseImage` in this repository to build on. If it changes, this image is rebuilt and re-versioned too |

Images are named `<registry>/<org>/<image name>`; the registry and org come from [configuration](configuration.md#docker). Labels for the source repository and package version are added for you.

```toml
[package]
contents = 'BaseImage'

[docker]
tags = ['stable']
labels = ['team=core']
buildArgs = ['VERSION=1']
```

## `[sql]`

A database is a folder of migration scripts built into a docker image with Grate, then verified: the build starts a throwaway container for the engine, runs the migrations and checks the result.

| Key | Meaning |
|---|---|
| `dialect` | Required: `MsSql` or `Postgres`. The matching `ISqlServer` or `IPostgres` plugin must be on the build |
| `schemas` | Schemas the database owns and is checked against |
| `ignored` | Objects to leave out of the checks |
| `verificationDockerTag` | Tag of the image used for verification. Default `latest` |

```toml
[package]
contents = 'GrateDatabase'

[sql]
dialect = 'postgres'
schemas = ['demo', 'audit']

[docker]
localBaseImage = 'grate-base'
```

A `[sql]` table needs a `[docker]` table and exactly one dockerfile.

When a release is promoted, its database image is also tagged `current-schema`: the schema that is about to be released. Use it as the tag to build on or test against when you want the current schema. It is not added to candidates, and application images and base images never get it.

## `[ef]`

Generates an Entity Framework context from a database component in the same repository (the build fails if `databaseName` names no `[sql]` component, and when the database changes the context is regenerated and re-versioned).
The folder must also be a `[dotnet]` component with a `targetFramework`.

| Key | Required | Meaning |
|---|---|---|
| `databaseName` | yes | The `[sql]` component to scaffold from |
| `contextName` | yes | Name of the generated context |
| `contextFolder` | yes | Where the context goes |
| `schemas` | yes, at least one | Schemas to scaffold |
| `modelsFolder`, `modelsNamespace`, `contextNamespace` | no | Where and under which namespace the models and context are written |
| `pluralise` | no | Pluralise entity names. Default `false` |

```toml
[package]
contents = 'Assembly'

[dotnet]
targetFramework = 'net10.0'

[ef]
databaseName = 'Db'
contextName = 'MyContext'
contextFolder = 'Context'
modelsFolder = 'Context/Models'
schemas = ['demo']
```

## `[octopus]`

| Key | Meaning |
|---|---|
| `projects` | Required. Octopus project names; each gets a release |
| `space` | Octopus space name. Default `Default` |

With `deploymentPackage = true` in `[package]`, the component also produces a deployment package named `<component>.Deployment`, pushed as the thing Octopus deploys:

- for a `[dotnet]` component it holds the publish output (in `app/`), plus anything listed in `deploymentFiles`;
- for a `[sql]` component it holds the whole project folder (in `content/`) minus project files, `bin`, `obj`, `config`, Paket files, dockerfiles and the `build.toml`.

`deploymentFiles` entries are relative to the component folder; `./config.json` and `config.json` both work. A deployment package for anything else is an error.

```toml
[package]
contents = 'Executable'
deploymentPackage = true
deploymentFiles = ['./config.json']

[dotnet]
selfContained = false
targetFramework = 'net10.0'

[octopus]
projects = ['web']
space = 'Apps'
```
