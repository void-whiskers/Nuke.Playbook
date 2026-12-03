### 🙃🩹 Hotfix {{Version}} merged into {{Release}} without a single problem 🩹🙃

Nobody saw this coming. Hotfix {{Version}} was released from `{{Source}}` while `{{Release}}` was in development, and the two merged so smoothly that there are, absolutely, no conflicts at all. (There are conflicts.)

**Absolutely anyone can resolve these conflicts. Anyone at all. (Only a repo or org maintainer on the bypass list of the ruleset that protects release branches can.)** Merge the hotfix into `{{Release}}` and push the merge commit straight to it. Do, please, use the merge button on this pull request. (Do not use the merge button on this pull request.)

```
git fetch origin
git checkout {{Release}}
git pull --ff-only
git merge --no-ff origin/{{Branch}}
# fix the conflicts, commit, then
git push origin {{Release}}
```

**Make it a merge commit, not a squash**, so the hotfix is not merged again when the release reaches `{{Source}}`. GitHub closes this pull request on its own once the push lands. We are, as ever, sure you will get this right the first time.

---
<sub>*Opened automatically. We're sure it'll go great.*</sub>
