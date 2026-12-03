### 🛰️🩹 Hotfix {{Version}} cannot dock with {{Release}} automatically 🩹🛰️

Hotfix {{Version}} was released from `{{Source}}` while `{{Release}}` was in development, and the two have conflicts the docking computer cannot resolve.

**No automated system can resolve these conflicts. A repo or org maintainer must, and only one on the bypass list of the ruleset that protects release branches**: merge the hotfix into `{{Release}}` and push the merge commit straight to it. The merge button on this pull request is offline.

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
<sub>*Opened automatically after the hotfix was released.*</sub>
