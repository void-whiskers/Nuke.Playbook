### ☠️🔥 BUILD #[1.1.1-boop.42](https://example.com) IS DEAD. IT IS OVER. 🔥☠️

---
Our lone build agent went out into that data center full of hope and promise and it is **NOT COMING BACK**. Somewhere out there, mid-pipeline, it looked at your changes and simply gave up on life. This is not a drill. This is not a flaky test. The dream is over.

Well you **might** not have broken the build but there's only really one way to find out: go look at the logs and find out!!

#### If it was your changes that did it:
Firstly, what are you playing at fool?? You have brought this catastrophe upon us all. Go push another change to fix it after reviewing the logs, and perhaps take a moment to reflect on your life choices.

You can run most of the build process locally by running `nuke` in the root of your repository, I highly recommend you do that before you inflict any more of this upon the rest of us!

If this is a release PR (`release-x.x.x` => `main`) then congratulations, you've achieved a whole new tier of disaster - make it the repo or org owner's problem as we shouldn't have gotten into this state.

#### If it wasn't your changes:

Then rejoice, for you are innocent, and go shout at the repo or org owner instead - it's their problem now as they made this whole ~~crappy~~ thing, and clearly it has failed us all in our darkest hour.

Also post in a public channel how bad they are at doing anything. That'll teach them!

---

Here are the smouldering remains of what we do know about your build:



<details open>
<summary>⚠️ Testing</summary>

#### Unit Tests (0.28s total)

| Project | Status | Duration |
| --- | --- | --- |
| Nuke.Playbook.Tests | ❌ 1 failed, ✅ 14 passed, ❓ 0 skipped<br>↳ Changes.SomeTests.SomeFailingTest | 0.28s |

#### Database Verification (0s total)

| Database | Detail | Duration |
| --- | --- | --- |
| Payments | ❌ Migration failed - Local database migrations did not execute successfully (DB: Payments) | 0s |

</details>



<details open>
<summary>🐙 Octopus Releases</summary>

#### Octopus Releases

| Project | Version | Detail | Deployments |
| --- | --- | --- | --- |
| Api | [1.1.0](https://octopus.example.com/app#/Spaces-1/releases/Releases-101) | Release Created, with packages:<br>↳ 📦 Deploy Api 1.1.0 (Api.Nuget) | ✅ [Staging](https://octopus.example.com/app#/Spaces-1/projects/api/deployments/releases/1.1.0/deployments/Deployments-201) (Completed) |

</details>

---
<sub>Have you tried turning it off and on again? No? Didn't think so.</sub>
