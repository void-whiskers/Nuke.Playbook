# The release flow

Playbook is almost trunk-based. There is always exactly one **release branch** (`release-X.Y.Z`) under active development, and it is the repository's **default branch**. `main` (or `master`)
holds what has been released. A release candidate is built on the release branch and then **promoted**: the packages built for the candidate are republished at the release version, not rebuilt.

```text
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
   every component and tags `vnext-X.Y.Z` on `main`. The candidate build has to have finished and passed first: if the `X.Y.Z-components` tag is missing or empty the versioning build fails and says so,
   and you build the pull request again once the release branch build is done. Likewise, the `Promote` run fails if `vnext-X.Y.Z` has no components, rather than releasing nothing.
   The release branch also has to contain everything on `main`: if a hotfix was released after the branch was cut and has not been merged into it, the versioning build fails and says to ask a repo or org owner to make sure the release branch is up to date by merging `main` into it (a hotfix that conflicts opens a pull request with the steps, see [Hotfixes](#hotfixes)). A ruleset that requires branches to be up to date stops the merge as well, but this check does not depend on it.
4. Merge it. The push to `main` triggers the `main` workflow, which runs `Promote`:
   - packages and images built as candidates are republished at the release version (nothing is rebuilt);
   - the release tag `X.Y.Z` is created with the release notes, and a GitHub Release is created from it;
   - the `component-versions` tag is updated to the versions now released;
   - the next release branch `release-X.(Y+1).0` is cut, made the default branch, and the merged one is deleted. Pull requests still open against the merged branch are moved onto the new one and
     their comment is replaced with a notice (see [Open pull requests](#open-pull-requests-when-a-release-is-cut));
   - the `vnext` tag is removed.

## Versioning everything

Only components with changes are versioned and packed. To version every component whatever git says changed (a hotfix that should ship new packages for everything, say), put the label `version:all` on a pull
request that is merged into the release branch. The pull request build itself versions everything. The release candidate is built from a push, with no pull request, so it reads the labels of the issues and
pull requests named by the commits merged since the last release (a squash merge names its pull request, as `(#123)`): one with the label is enough, and it counts for every candidate built on that branch
until the release is made. The candidate records every component in the `X.Y.Z-components` tag, so the versioning pull request and the release carry them all. Components marked as unversioned stay unversioned.
The label has to exist in the repository, and the build reads it by name without regard to case.

## Software bills of materials

Call `.WithSbom("Your.Product.sbom")` on the build definition (it is off unless you do) and a release candidate makes a CycloneDX software bill of materials for each package, application and image, and
packs them all into one NuGet package with that name. The package is versioned with the build (`1.2.0-rc.4` for the candidate). Only release candidate builds and promotion deal with them: branch and pull
request builds do not. A bill that cannot be made fails the build.

- **Packages and applications** (anything made from a .NET project: NuGet libraries, dotnet tools, Paket and deployment packages, and executables shipped as an image): the bill is made from the project's
  restored dependencies, with the `CycloneDX` tool from your repository's tool manifest. It is made for every one in the repository, changed or not, so that the bills are of the whole release, and goes in the package under `sbom/dotnet/`.
- **Images** (every image in the repository, whether or not the release changed it): the image is saved with `docker save` and scanned by the official Syft image, pinned to a version and digest in Playbook.
  The scanner is only given the folder holding the saved image, never the docker socket. Only packages are listed, not every file they own (the files were most of a scan: about 95% of the entries).
  An image the build did not change is pulled at the version it was released at first. These go in the package under
  `sbom/docker/`. The images are looked at one at a time (the bill and the scan of an image, then its archive is removed), so only one archive is on the disk at once.
- **Where the package goes.** With the Octopus plugin it is a deployment package like any other: pushed (with build information) only to the built-in feed of each space where a project of the repository lists
  it in its deployment process, selected by the release of every project that lists it, and promoted in those spaces with the release. If no process lists it, nobody uses it: it is not pushed, a warning says
  so, and the release makes the bills it attaches itself (see below). It does not go to the NuGet feed. Without the Octopus plugin it goes to a feed of its own, `SbomFeed` and
  `SbomToken` (`NUKE_SBOMFEED`, `NUKE_SBOMTOKEN`), which are required in CI when `WithSbom` is used and there is no Octopus plugin.
- **Promotion** downloads the candidate's package, changes the versions inside every bill to the versions the release gives, pushes it as the release version (`1.2.0`), and attaches the files to the GitHub
  Release, loose, as `<name>.dotnet.cdx.json` and `<name>.docker.cdx.json`. The other packages carry no bills of materials: this package is where they all are, for whatever deploys them.
- **When the candidate pushed no package** (no Octopus process lists it), promotion makes the bills itself and attaches them the same way: it restores the repository and makes the bill of every package
  and application at the version the release gives it, and pulls every image at its release tag to make the image bills. The candidate records the package's version in its tag only once the package is
  pushed, which is how the release knows which to do.

A local build only makes them with `--localSbom`, and then on whatever branch you are on, so they can be tried out. Without `--localNugetPush` (or `--localOctopus`) the package is packed but not pushed, so you
can look at the files and the package under `.build_temp`.

They are written as CycloneDX 1.6, not the newest version the tools default to, because many parsers and platforms stop at 1.6. The tools are written as the list of vendor, name and version that every version of the format accepts, and the files are indented, because several viewers read nothing else.

The files are written under `.build_temp/sbom` while the build runs. They are attached while the release is still a draft, as a published release can be immutable, and an attachment that is there already
with the same size is left alone, so a release that failed part of the way can be run again.

## Image scans on the release

With a scanner (see [Grype](plugins.md#grype-igrypescanning)), promotion scans every image in the repository again, promoted or not, at its release tag: each is pulled, as promotion only tags it in
the registry. The GitHub Release says how many vulnerabilities of each severity were found in each image, and each scanner's full report is attached to it as `<image>.<scanner>.json`. This is what is
known about everything the release ships on the day it ships. A finding never fails the release, whatever `DockerScanFailOn` says: the release is merged by then, and the candidate's scans are the ones that
can stop it. The git tag keeps the release notes only.

## Release notes

Reference issues in commit messages or pull request titles and descriptions as `#123`. For each referenced issue that exists in the repository, a section headed `Release Notes` (a Markdown heading of one to four `#`, for example `## Release Notes`) in the issue body
becomes that issue's entry in the release notes. Issues without the section are left out. The notes are posted on pull requests, written into the tag and used for the GitHub Release.

A pull request is read the same way: a `Release Notes` section in its own description becomes an entry too, so a change with no issue can say what it did in the pull request. Once the pull request is merged, the
commit it leaves names it (`(#123)`), so its notes carry on into the release.

## Open pull requests when a release is cut

When a release ships, or a major release branch is cut, the release branch that pull requests were based on is deleted. Every pull request still open against it is retargeted onto the new release branch, and
its Playbook comment is replaced with a notice, in the build's tone, saying that a release was cut without it, that it now points at the new branch, and how to merge that branch into its own:

```bash
git fetch origin
git merge origin/release-X.Y.Z
git push
```

A pull request cannot merge until it is up to date with its target, so the merge is needed before anything else. The notice is replaced by the normal build comment the next time the pull request builds.
Retargeting uses the `REPO_TOKEN`, as setting the default branch does.

## Hotfixes

Run the `hotfix` workflow (manual, started from `main` or `master`: it fails at its first step from any other branch). It cuts `release-X.Y.(Z+1)` from `main` as a second release branch **without** making it the default branch, so the main line of development carries on.
Fix on that branch, open a pull request into `main`, and merge: the same versioning and `Promote` steps release the hotfix, deleting only the hotfix branch.

A hotfix does not replace the release under development, and it does not retarget or comment on any pull request. Instead, once it is released, `main` is merged into the open release branch (`release-*`) so
the fix is not lost from the next release:

- If the merge is clean, GitHub makes it with a merge commit and nothing more happens. If the release branch already has the hotfix, nothing happens either.
- If the branches conflict, a branch `hotfix-merge/X.Y.Z-into-release-A.B.C` is created from `main`, and a pull request from it into the release branch is opened, with the steps in it. It is not merged with its
  button: a repo or org maintainer who is on the bypass list of the ruleset that protects release branches merges the branch into the release branch locally, resolves the conflicts, and pushes the merge commit
  straight to the release branch. It has to be a merge commit, not a squash, so the hotfix is not merged again when the release reaches `main`; GitHub closes the pull request once the push lands. Without a
  merge commit the release branch would still lack the hotfix as far as git is concerned, and the versioning pull request would fail the check below.

The merge, the branch and the pull request are made with the `REPO_TOKEN`, so its account must be allowed past the release branches' pull request rule, merge commits must be allowed on release branches, and
the repository must allow GitHub Actions to approve pull requests (if it does not, the approval is skipped with a warning and the pull request waits for two people).

## Major releases

Run the `major-release` workflow (manual, started from `main` or `master`: it fails at its first step from any other branch). It cuts `release-(X+1).0.0` from the current release branch, makes it the default branch, retargets open pull requests onto it, replaces their comment
with the notice described in [Open pull requests](#open-pull-requests-when-a-release-is-cut), and deletes the superseded release branch. The new branch starts from the open release branch, not from `main`, so nothing in that release is lost. It refuses to run, and cuts nothing, unless:

- there is exactly one release branch, with a patch number of 0 (a branch such as `release-1.0.1` is a hotfix in progress: release it first);
- that release branch has everything that is on `main`, which is not the case when a hotfix was released after it was cut and has not been merged in. Ask a repo or org owner to merge `main` into the release branch (a hotfix that conflicts opens a pull request with the steps) and run the workflow again.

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
- **A release that fails part of the way is finished by running it again.** Promoting tags the release, creates the GitHub release as a draft, cuts the next release branch, hands the default branch over, merges a
  hotfix into the open release, publishes the GitHub release and finally removes the `vnext` marker. Each step checks what is there before it changes anything, so run the `main` workflow again (re-run the
  failed run, or push to `main`): steps that are done say so and are skipped, and the `vnext` tag, which stays until the very end, makes the run a release again. Failures that look transient (GitHub or the network
  being unavailable) are retried up to three times, after 2, 4 and 8 seconds, before the run fails. Two things are never repaired by a run: a release tag that already points at a different commit (a tag is never
  moved, and the run fails saying so), and a GitHub release that was published by hand. A major release that failed is finished the same way, by running the workflow again.
