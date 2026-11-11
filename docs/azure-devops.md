# Azure DevOps

GitHub Actions is the supported CI host. A build on Azure DevOps runs, versions, compiles, tests, packs and pushes as it does anywhere, and a release build still tags the repository and pushes the tag. What the
release flow does through the GitHub API has no Azure DevOps equivalent yet, and **there are no plans to add one soon**: the steps below are skipped, not failed.

## What does not happen on Azure DevOps

| Step | On GitHub | On Azure DevOps | Issue |
|---|---|---|---|
| Next release branch becomes the default branch, open pull requests are retargeted | Done after a minor release | Not done: change the default branch and retarget the pull requests yourself | [#5](../../issues/5) |
| A release is created, carrying the release notes | A GitHub release | Only the tag is created and pushed | [#6](../../issues/6) |
| Release notes are gathered from the issues the commits reference | From GitHub issues | Work items are ignored, so the notes are empty | [#7](../../issues/7) |
| The pull request's own title and description are searched for referenced issues | Done | Not done | [#8](../../issues/8) |
| A "build started" comment, later replaced by the results comment | Posted | No comment is posted | [#9](../../issues/9) |

Labels do not exist on an Azure DevOps pull request build either, so the `deploy:<environment>` label that requests an Octopus deployment cannot be used there.

## What this means for a release

The branch handling in [The release flow](release-flow.md) still decides the version of every build, and the tags still record each release. After a minor release you have to do by hand what the flow does
for you on GitHub: make the new `release-x.y.z` branch the default and move open pull requests onto it. Treat the release notes as something you write yourself.
