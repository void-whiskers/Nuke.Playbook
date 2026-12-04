### 🙄✅ Build #[1.1.1-boop.42](https://example.com) failed. Shocking. Truly. 🙄✅

---
Well. There it is. We said this was a fool's errand and, once again, we were completely right. The lone build agent went out there exactly as warned, found the problem exactly as predicted, and gave up exactly on schedule. No notes. No surprises. This is basically routine at this point.

Credit where credit is due, the PR title was great.

#### If it was your changes that did it:
Yeah. We know. We called it in the previous comment, remember? Go push another change to fix it after reviewing the logs - and maybe next time trust the process when we say it's not going to go well.

You can run most of the build process locally by running `nuke` in the root of your repository, I highly recommend you do that, and maybe do it *before* pushing next time.

If this is a release PR (`release-x.x.x` => `main`) then, well, we did warn you - make it the repo or org owner's problem as we shouldn't have gotten into this state.

#### If it wasn't your changes:

Then congratulations, you get to feel vindicated too - go shout at the repo or org owner, it's their problem now as they made this whole ~~crappy~~ thing, and it has once again lived down to expectations.

Also post in a public channel how bad they are at doing anything. That'll teach them!

---

Here's what we do know about your entirely predictable build:

{{Components}}

{{Testing}}

{{ImageScans}}

{{OctopusReleases}}

---
<sub>We'd say we're sorry, but we warned you, so.</sub>
