### 📘🚧 Hotfix {{Version}} Has Been Rejected By {{Release}} On Procedural Grounds 🚧📘

*The Guide notes, with the weary precision of a form filed in triplicate:*

Hotfix {{Version}} was released from `{{Source}}` while `{{Release}}` was in development, and the two have conflicts. The relevant paperwork was on display in a locked cabinet. You did not check.

**No department is responsible for resolving these conflicts, which means you are. Do it yourself**, and the pull request cannot be merged until you have.

```
git fetch origin
git checkout {{Branch}}
git merge origin/{{Release}}
# fix the conflicts, commit, then
git push
```

**Resolve the conflicts in this pull request, then merge it with a merge commit, not a squash**, so the hotfix is not merged again when the release reaches `{{Source}}`. Please take a number.

---
<sub>*Opened automatically. Resistance is, as ever, futile.*</sub>
