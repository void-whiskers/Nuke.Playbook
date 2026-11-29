### 🏰🩹 Hotfix {{Version}} is barred from the keep of {{Release}} 🩹🏰

Hotfix {{Version}} rode out from `{{Source}}` whilst `{{Release}}` was yet under construction, and the two stand at odds, with conflicts no clerk could settle alone.

**None shall resolve these conflicts in thy stead. Thou must do it thyself**, and this pull request shall not be merged until thou hast.

```
git fetch origin
git checkout {{Branch}}
git merge origin/{{Release}}
# fix the conflicts, commit, then
git push
```

**Settle the conflicts in this pull request, then merge it with a merge commit, not a squash**, lest the hotfix be carried in twice when the release reaches `{{Source}}`.

---
<sub>*This summons was raised of its own accord once the hotfix was proclaimed.*</sub>
