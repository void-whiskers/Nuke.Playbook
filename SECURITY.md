# Security Policy

## Supported Versions

Security fixes are made to the latest release, either as a hotfix or in the next release. Earlier releases are not patched.

## What Counts as a Security Problem

Playbook runs in CI with tokens that can push to the repository, change its default branch, publish packages and images, and deploy. As well as ordinary vulnerabilities in the code, these are security problems:

- anything that could leak a token, password or connection string, whether into a log, an artifact or a pull request comment;
- anything that lets code in a pull request act with the permissions of a release build;
- anything that publishes or deploys something that was not reviewed.

## Reporting a Vulnerability

Use GitHub private vulnerability reporting:

1. Open the **Security** tab of the [`void-whiskers/Nuke.Playbook`](https://github.com/void-whiskers/Nuke.Playbook) repository.
2. Click **Report a vulnerability** to open a private advisory draft.
3. Describe the problem, how to reproduce it, and its likely impact. A suggested fix is welcome. Remove real tokens and secrets from any logs you attach.

Please do not open a public issue or discuss the problem in public until a fix has been released.

## What to Expect

Playbook is maintained by a small team on a best-effort basis, so there is no guaranteed response time. We will:

- acknowledge the report in the advisory;
- work on the fix there with you, in a temporary private fork when code is involved;
- credit you in the advisory and the release notes, unless you ask us not to.
