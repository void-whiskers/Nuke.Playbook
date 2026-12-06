# GitHub setup

The release flow changes branches, pull requests, tags and releases on your behalf, so the repository has to allow it. Nuke.Playbook builds itself with Playbook, and its own settings are used as the example below.
What each workflow does is in [The release flow](release-flow.md); the parameters it reads are in [Configuration](configuration.md#in-github-actions).

## Repository settings

| Setting | Value | Why |
|---|---|---|
| Default branch | the current `release-X.Y.Z` branch | Playbook moves it to the next release branch when a release ships |
| Pull requests: allow squash merging | on, and the default | Feature branches are squashed into the release branch |
| Pull requests: allow merge commits | on | Release branches are merged into `main` with a merge commit, and a hotfix is merged into the open release branch with one |
| Pull requests: allow rebase merging | off | Not used |
| Pull requests: automatically delete head branches | on | Cleans up feature and hotfix branches. Release branches are deleted by Playbook once they are released |
| Pull requests: always suggest updating pull request branches | on | A pull request has to be up to date with its target before it can merge, and this gives it the button |
| Actions: workflow permissions | read | The workflows ask for the permissions they need (`contents: write`, `packages: write`, `pull-requests: write`, and `checks: write` for a build that scans images, which lists what it finds in a check) |
| Actions: allow GitHub Actions to create and approve pull requests | on (Settings, Actions, General, Workflow permissions; an organisation can switch it off for all its repositories, and then the box is greyed out) | When a hotfix conflicts with the open release, Actions gives the pull request that is opened for it its first approval. Without it the approval is skipped with a warning |
| Actions: allowed actions | GitHub-owned and verified creators | The workflows use `actions/checkout`, `actions/cache` and Docker's buildx setup action |

## Secrets and variables

| Where | Name | Value |
|---|---|---|
| Repository secret | `NUKE_OCTOPUSTOKEN` | An Octopus service account API key (only with the Octopus plugin) |
| Repository variables | `NUKE_DOCKERREGISTRY`, `NUKE_DOCKERORG` | The registry (for example `ghcr.io/my-org`) and organisation images are pushed under |
| Repository variable | `NUKE_NUGETFEED` | The NuGet feed packages are pushed to and promoted from |
| Repository variable and secret | `NUKE_SBOMFEED`, `NUKE_SBOMTOKEN` | The feed the software bills of materials package goes to (only with `WithSbom(...)` and no Octopus plugin, which takes the package itself) |
| Repository variable | `NUKE_OCTOPUSURL` | The Octopus server |
| **Environment** secret | `REPO_TOKEN` | A token that can change the default branch, retarget pull requests, merge branches and open pull requests |

`REPO_TOKEN` is an environment secret, not a repository secret, so only jobs that ask for the environment can read it. Create an environment named `release`, add the secret to it, and under "Deployment branches
and tags" allow only `main` and `master`. The `main` and `major-release` workflows declare `environment: release`; the build, which runs on pull requests, never has the token.

Use a classic personal access token of a bot account with the `repo` scope (`public_repo` is enough for a public repository), authorised for SAML single sign-on if your organisation uses it, with an expiry date.
The bot has to be an admin of the repository, because changing the default branch needs it, and has to be on the bypass list of the rulesets below. `GITHUB_TOKEN` is used for everything else, including the
Docker and NuGet tokens when pushing to GitHub's own registries. The full list of parameters is in [Configuration](configuration.md#in-github-actions).

## Rulesets

Two rulesets protect the branches. Both have the bot account (here, a team it belongs to) and organisation admins on their bypass list: Playbook creates and deletes release branches and merges into them, none of which can
go through a pull request.

| | `main` | `release candidates` |
|---|---|---|
| Applies to | `refs/heads/main` (and `master`, if you use it) | `refs/heads/release-*` |
| Restrict deletions | on | on |
| Block force pushes | off | on |
| Require a pull request | on | on |
| Allowed merge methods | merge commit | squash and merge commit |
| Required approvals | 1 | 2 |
| Dismiss stale approvals, require approval of the last push, require conversations resolved | on | on |
| Required status checks | `ubuntu-latest` from GitHub Actions (here also `GitGuardian Security Checks`) | `ubuntu-latest` from GitHub Actions |
| Require branches to be up to date | on | on |
| Do not enforce on creation of the branch | off | **on** |

Things that matter, and that are easy to get wrong:

- **Do not enforce the status checks when a release branch is created.** Playbook pushes the next `release-X.Y.Z` branch itself, and no pull request or build has run on it yet.
- **Do not require linear history on `release-*`.** The next release branch is cut from the tip of `main`, which after a release is a merge commit, and the push is refused if the rule is on. Release branches also receive merge commits from hotfixes.
- **`main` takes merge commits only**, so the history of each release branch is kept on `main`.
- **"Require branches to be up to date" is what stops a pull request from merging after a release is cut.** Playbook retargets the open pull requests onto the new release branch and replaces their comment with a notice saying to merge it.
- **The status check name has to match the job name.** The workflows have one job, `ubuntu-latest`. A required check that no workflow produces blocks every pull request forever.
- **Whoever pushes has to be allowed past the rules.** Playbook creates the next release branch and deletes the merged one at the end of a release, with the credentials the workflow's checkout step uses. With the rulesets above, that account
  must be on the bypass list. In this repository the `main` and `major-release` workflows check out with `REPO_TOKEN`, so the bot pushes and only the bot needs the bypass. The `hotfix` workflow checks out with `GITHUB_TOKEN`: all it does is
  create the hotfix branch.
- **Pushes made with `REPO_TOKEN` start workflows; pushes made with `GITHUB_TOKEN` do not.** The next release branch, pushed by the `main` workflow, therefore gets a build, and the hotfix branch, pushed by the `hotfix` workflow, does not.

## Things the flow expects to exist

- **Release notes** come from issues: reference them as `#123` in commit messages and pull request descriptions, and give each issue a `Release Notes` heading. See [The release flow](release-flow.md#release-notes).
- **Deployment labels:** with the Octopus plugin, a pull request label `deploy:<environment>` asks for a deployment. The labels have to exist in the repository.
- **Version everything label:** a pull request label `version:all` versions every component, see [The release flow](release-flow.md#versioning-everything). It has to exist in the repository.
- **Packages:** images pushed to GitHub's container registry are published under `NUKE_DOCKERORG`; the repository must be allowed to publish packages there.
- **Branch names:** feature branches `feat/...`, release branches `release-X.Y.Z`, and a hotfix branch `release-X.Y.Z` cut by the `hotfix` workflow. The workflows that cut branches (`major-release`, `hotfix`) must be started from `main` or
  `master`; see [Getting started](getting-started.md#5-workflows).

