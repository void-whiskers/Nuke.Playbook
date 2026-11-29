### 🏴‍☠️🚑 Hotfix {{Version}} be stuck at the dock o' {{Release}}! 🚑🏴‍☠️

We shipped hotfix {{Version}} from `{{Source}}` whilst `{{Release}}` were still bein' built, and the two be tangled in conflicts the ship's cat can't sort.

**No one else be fixin' these conflicts, so ye have to do it yerself**, and this pull request can't be merged till ye have.

```
git fetch origin
git checkout {{Branch}}
git merge origin/{{Release}}
# fix the conflicts, commit, then
git push
```

**Untangle the conflicts in this pull request, then merge it with a merge commit, not a squash**, so the hotfix don't get hauled aboard twice when the release reaches `{{Source}}`.

---
<sub>*Opened by the ship itself once the hotfix had sailed.*</sub>
