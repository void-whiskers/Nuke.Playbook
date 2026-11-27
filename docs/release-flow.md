# The release flow

Playbook is almost trunk-based. There is always exactly one **release branch** (`release-X.Y.Z`) under active development, and it is the repository's **default branch**. `main` (or `master`)
holds what has been released. A release candidate is built on the release branch and then **promoted**: the packages built for the candidate are republished at the release version, not rebuilt.

```
feat/my-change ──PR──▶ release-1.4.0 ──PR──▶ main
                       (default branch,       (tagged 1.4.0, then
                        builds 1.4.0-rc.N)     release-1.5.0 is cut
                                               and made the default)
```

## Branches and the versions they build

Every component is versioned independently, and only components that changed (or depend on something that changed) get a new version.

| You push or open | Build type | Component versions |
|---|---|---|
| `feat/<name>` | Branch | next minor with the branch as prerelease, e.g. `1.4.0-my-change.7` when 1.3.x is the last release (first 15 characters of the name, then a per-branch build number) |
| a pull request into a release branch | Pull request | the version of that release branch with `-pull-<pr number>.<build>` |
| `release-X.Y.Z` | Release candidate | `X.Y.Z-rc.<build>` |
| a pull request `release-X.Y.Z` into `main` | Versioning pull request | `X.Y.Z-versioning`; this build decides the release |
| `main` after that pull request merges | Release | `X.Y.Z` |

The bump (major, minor or patch) is the difference between the last released version and the version in the release branch's name. Nothing is bumped by commit message or label; you choose by
which branch you cut.

## Cutting a release

1. Work on feature branches (`feat/...`), merging pull requests into the current `release-X.Y.Z` branch. Each pull request build comments its results on the pull request.
2. Each push to the release branch builds release candidates (`-rc`) and publishes them to your feed and registry. A passing candidate build records the component versions it published in an
   `X.Y.Z-components` tag.
3. When ready, open a pull request from the release branch into `main`. Its build is the **versioning pull request**: it reads the candidate versions from that tag, works out the final version of
   every component and tags `vnext-X.Y.Z` on `main`.
4. Merge it. The push to `main` triggers the `main` workflow, which runs `Promote`:
   - packages and images built as candidates are republished at the release version (nothing is rebuilt);
   - the release tag `X.Y.Z` is created with the release notes, and a GitHub Release is created from it;
   - the `component-versions` tag is updated to the versions now released;
   - the next release branch `release-X.(Y+1).0` is cut, made the default branch, and the merged one is deleted;
   - the `vnext` tag is removed.

## Release notes

Reference issues in commit messages or pull request titles and descriptions as `#123`. For each referenced issue that exists in the repository, a section headed `## Release Notes` in the issue body
becomes that issue's entry in the release notes. Issues without the section are left out. The notes are posted on pull requests, written into the tag and used for the GitHub Release.

## Hotfixes

Run the `hotfix` workflow (manual, from `main`). It cuts `release-X.Y.(Z+1)` from `main` as a second release branch **without** making it the default branch, so the main line of development carries on.
Fix on that branch, open a pull request into `main`, and merge: the same versioning and `Promote` steps release the hotfix, deleting only the hotfix branch.

## Major releases

Run the `major-release` workflow (manual, from `main`). It cuts `release-(X+1).0.0` from the current release branch, makes it the default branch, retargets open pull requests onto it and deletes the
superseded release branch. It requires exactly one release branch to exist.

## Local builds

A local build versions according to the branch you are on, the same as CI, and builds and tests what changed compared with the default branch. It publishes nothing
unless you opt in with the `--local*` flags in [Configuration](configuration.md#local-switches).

## Octopus

With the Octopus plugin, each build creates a release for every `projects` entry in `[octopus]`, in a channel chosen by the build type: `00.Development` for feature branches and pull requests,
`01.Releases` for release candidates, `02.Production` for the release. Your Octopus projects need channels with those names. A pull request
label `deploy:<environment>` (for example `deploy:staging`) asks for automatic deployment to that environment, and the outcome is reported on the pull request.

## Known limitations

- **Central package versions do not version dependants.** Only `paket.dependencies` and `paket.lock` at the repository root are watched: a change to either versions every .NET component that uses Paket. A change
  to `Directory.Packages.props`, or to a project's NuGet `packages.lock.json`, versions nothing, although every project using the packages is affected. Version those components by changing something in them.
- **A release that fails part of the way is not designed to be repeated.** Promoting tags the release, then (on GitHub) creates the release, cuts the next release branch, hands the default branch over, deletes
  the merged branch and finally removes the `vnext` marker. A failure leaves everything done before it in place. Running the promote again repeats every step, and is expected to stop at the first one that cannot be
  repeated (GitHub refuses a second release for a tag, and git refuses to move a tag that exists), so finish the remaining steps by hand: cut the next `release-x.y.z` branch, make it the default, delete the merged
  branch and delete the `vnext-x.y.z` tag.
