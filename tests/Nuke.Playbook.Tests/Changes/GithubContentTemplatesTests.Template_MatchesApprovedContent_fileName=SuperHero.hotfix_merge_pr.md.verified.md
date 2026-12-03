### 🦸🩹 Hotfix {{Version}} needs backup getting into {{Release}} 🩹🦸

Hotfix {{Version}} flew out from `{{Source}}` while `{{Release}}` was still in development, and the two are in conflict. Even a hero cannot merge this one alone.

**There is no sidekick for this one. It takes a repo or org maintainer, and only one on the bypass list of the ruleset that protects release branches**: merge the hotfix into `{{Release}}` and push the merge commit straight to it. Do not use the merge button on this pull request.

```
git fetch origin
git checkout {{Release}}
git pull --ff-only
git merge --no-ff origin/{{Branch}}
# fix the conflicts, commit, then
git push origin {{Release}}
```

**Make it a merge commit, not a squash**, so the hotfix is not merged again when the release reaches `{{Source}}`. GitHub closes this pull request on its own once the push lands.

---
<sub>*Opened automatically after the hotfix saved the day.*</sub>
