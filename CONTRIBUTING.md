# Contributing to Nuke.Playbook

Thank you for helping. Bug reports, ideas, documentation fixes and code are all welcome.

This project follows a [code of conduct](CODE_OF_CONDUCT.md), and everyone who takes part agrees to keep to it.

## Issues

- **Bugs and ideas:** open an issue with the matching template. Remove tokens, passwords and connection strings from anything you paste.
- **Bigger changes:** open an issue first, so that we can agree on the approach before you spend time on it.
- **Security problems:** do not open an issue. Report them privately, as [SECURITY.md](SECURITY.md) describes.

## Setting up

You need:

- the .NET SDK version in [`global.json`](global.json);
- Docker, for the SQL, registry and NuGet feed tests, which fail rather than skip without it;
- the Nuke global tool: `dotnet tool install Nuke.GlobalTool --global`.

Then:

```bash
dotnet tool restore && dotnet paket restore
nuke QuickBuild
dotnet test Nuke.Playbook.sln
```

[Developing Nuke.Playbook](docs/development.md) covers:

- the repository layout;
- building and testing;
- how the code is structured;
- the test suites;
- the conventions the build enforces;
- adding a plugin.

## Making a change

- **Branch from the default branch.** It is the current `release-X.Y.Z` branch, not `main`, and pull requests go into it. [The release flow](docs/release-flow.md) explains why.
- **Dependencies come from Paket.** Change `paket.dependencies` and each project's `paket.references`, not `PackageReference` versions in project files. A few packages have to be a plain `PackageReference` (Nuke.Common is one). If you think another one does, say so in the issue first.
- **Warnings are errors.** The build enforces `.editorconfig` and `BannedSymbols.txt`. Before you push, build the way CI does, then lint:

  ```bash
  dotnet build Nuke.Playbook.sln -c Release --no-restore -p:TreatWarningsAsErrors=true --warnaserror
  nuke QuickLint
  ```

- **Tests come with the change.** Unit tests use the fakes in `tests/Nuke.Playbook.TestHelpers`. Add an end-to-end scenario as well when the change alters what a build does.
- **Documentation:** update `docs/` when users will see the change.
- **One change per pull request.** Small pull requests get reviewed sooner.

## Pull requests

- Fill in the pull request template, and reference the issue the pull request closes, for example `Closes #123`.
- For an entry in the release notes, add a section headed `## Release Notes` to the description. Playbook reads it when it writes the release notes (see [Release notes](docs/release-flow.md#release-notes)).
- Every pull request runs the `build` workflow, and its `ubuntu-latest` job has to pass.
- Workflows on pull requests from forks wait for a maintainer to approve them, and run without the repository's secrets. If the build fails at a step that publishes or comments, rather than while building or testing, say so in the pull request and a maintainer will take it from there.
- Pull requests are squash-merged.

## Licence

Contributions are accepted under the project's [MIT License](LICENSE).
