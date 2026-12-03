### 🏰🩹 Hotfix {{Version}} is barred from the keep of {{Release}} 🩹🏰

Hotfix {{Version}} rode out from `{{Source}}` whilst `{{Release}}` was yet under construction, and the two stand at odds, with conflicts no clerk could settle alone.

**None shall resolve these conflicts in thy stead, save a maintainer of the repository or the realm who is named upon the bypass list of the ruleset that guards the release branches**: merge the hotfix into `{{Release}}` thyself and push the merge commit straight to it. Use not the merge button upon this pull request.

```
git fetch origin
git checkout {{Release}}
git pull --ff-only
git merge --no-ff origin/{{Branch}}
# fix the conflicts, commit, then
git push origin {{Release}}
```

**Make it a merge commit, not a squash**, lest the hotfix be carried in twice when the release reaches `{{Source}}`. This summons shall close of its own accord once the push lands.

---
<sub>*This summons was raised of its own accord once the hotfix was proclaimed.*</sub>
