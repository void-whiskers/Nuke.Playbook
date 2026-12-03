### 📘🚧 Hotfix {{Version}} Has Been Rejected By {{Release}} On Procedural Grounds 🚧📘

*The Guide notes, with the weary precision of a form filed in triplicate:*

Hotfix {{Version}} was released from `{{Source}}` while `{{Release}}` was in development, and the two have conflicts. The relevant paperwork was on display in a locked cabinet. You did not check.

**No department is responsible for resolving these conflicts, which means a repo or org maintainer is, provided they are on the bypass list of the ruleset that protects release branches (form BP-1, in triplicate).** Merge the hotfix into `{{Release}}` yourself and push the merge commit straight to it. The merge button on this pull request is for another form.

```
git fetch origin
git checkout {{Release}}
git pull --ff-only
git merge --no-ff origin/{{Branch}}
# fix the conflicts, commit, then
git push origin {{Release}}
```

**Make it a merge commit, not a squash**, so the hotfix is not merged again when the release reaches `{{Source}}`. GitHub closes this pull request on its own once the push lands. Please take a number.

---
<sub>*Opened automatically. Resistance is, as ever, futile.*</sub>
