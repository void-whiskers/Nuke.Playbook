### 🙃🩹 Hotfix {{Version}} merged into {{Release}} without a single problem 🩹🙃

Nobody saw this coming. Hotfix {{Version}} was released from `{{Source}}` while `{{Release}}` was in development, and the two merged so smoothly that there are, absolutely, no conflicts at all. (There are conflicts.)

**Nobody else is going to resolve these conflicts. You have to do it yourself**, and this pull request cannot be merged until you have.

```
git fetch origin
git checkout {{Branch}}
git merge origin/{{Release}}
# fix the conflicts, commit, then
git push
```

**Resolve the conflicts in this pull request, then merge it with a merge commit, not a squash**, so the hotfix is not merged again when the release reaches `{{Source}}`. We are, as ever, sure you will get this right the first time.

---
<sub>*Opened automatically. We're sure it'll go great.*</sub>
