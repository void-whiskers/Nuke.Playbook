### 🐎🩹 Hotfix {{Version}} got stuck at the gate of {{Release}} 🩹🐎

Hotfix {{Version}} rode out from `{{Source}}` while `{{Release}}` was still bein' built, and the two have got conflicts that won't settle without a human hand.

**Nobody else is gonna settle these conflicts, 'cept a repo or org maintainer on the bypass list of the ruleset that guards the release branches**: merge the hotfix into `{{Release}}` yourself and push the merge commit straight to it. Leave the merge button on this pull request alone.

```
git fetch origin
git checkout {{Release}}
git pull --ff-only
git merge --no-ff origin/{{Branch}}
# fix the conflicts, commit, then
git push origin {{Release}}
```

**Make it a merge commit, not a squash**, so the hotfix don't get merged twice when the release rides into `{{Source}}`. GitHub closes this pull request on its own once the push lands.

---
<sub>*Opened on its own once the hotfix was released.*</sub>
