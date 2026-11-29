### 🛰️🩹 Hotfix {{Version}} cannot dock with {{Release}} automatically 🩹🛰️

Hotfix {{Version}} was released from `{{Source}}` while `{{Release}}` was in development, and the two have conflicts the docking computer cannot resolve.

**No automated system can resolve these conflicts. You have to do it yourself**, and this pull request cannot be merged until you have.

```
git fetch origin
git checkout {{Branch}}
git merge origin/{{Release}}
# fix the conflicts, commit, then
git push
```

**Resolve the conflicts in this pull request, then merge it with a merge commit, not a squash**, so the hotfix is not merged again when the release reaches `{{Source}}`.

---
<sub>*Opened automatically after the hotfix was released.*</sub>
