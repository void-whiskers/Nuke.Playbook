### 🐎🩹 Hotfix {{Version}} got stuck at the gate of {{Release}} 🩹🐎

Hotfix {{Version}} rode out from `{{Source}}` while `{{Release}}` was still bein' built, and the two have got conflicts that won't settle without a human hand.

**Nobody else is gonna settle these conflicts. You have to do it yourself**, and this pull request can't be merged till you have.

```
git fetch origin
git checkout {{Branch}}
git merge origin/{{Release}}
# fix the conflicts, commit, then
git push
```

**Sort out the conflicts in this pull request, then merge it with a merge commit, not a squash**, so the hotfix don't get merged twice when the release rides into `{{Source}}`.

---
<sub>*Opened on its own once the hotfix was released.*</sub>
