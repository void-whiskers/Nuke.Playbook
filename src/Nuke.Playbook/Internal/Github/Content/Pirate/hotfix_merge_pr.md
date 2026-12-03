### 🏴‍☠️🚑 Hotfix {{Version}} be stuck at the dock o' {{Release}}! 🚑🏴‍☠️

We shipped hotfix {{Version}} from `{{Source}}` whilst `{{Release}}` were still bein' built, and the two be tangled in conflicts the ship's cat can't sort.

**No one else be fixin' these conflicts, save a repo or org maintainer on the bypass list o' the ruleset guardin' the release branches**: merge the hotfix into `{{Release}}` yerself and push the merge commit straight to it. Leave the merge button on this pull request be.

```
git fetch origin
git checkout {{Release}}
git pull --ff-only
git merge --no-ff origin/{{Branch}}
# fix the conflicts, commit, then
git push origin {{Release}}
```

**Make it a merge commit, not a squash**, so the hotfix don't get hauled aboard twice when the release reaches `{{Source}}`. GitHub closes this pull request on its own once the push lands.

---
<sub>*Opened by the ship itself once the hotfix had sailed.*</sub>
