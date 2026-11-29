### 🦸🩹 Hotfix {{Version}} needs backup getting into {{Release}} 🩹🦸

Hotfix {{Version}} flew out from `{{Source}}` while `{{Release}}` was still in development, and the two are in conflict. Even a hero cannot merge this one alone.

**There is no sidekick for this one. You have to resolve the conflicts yourself**, and this pull request cannot be merged until you have.

```
git fetch origin
git checkout {{Branch}}
git merge origin/{{Release}}
# fix the conflicts, commit, then
git push
```

**Resolve the conflicts in this pull request, then merge it with a merge commit, not a squash**, so the hotfix is not merged again when the release reaches `{{Source}}`.

---
<sub>*Opened automatically after the hotfix saved the day.*</sub>
