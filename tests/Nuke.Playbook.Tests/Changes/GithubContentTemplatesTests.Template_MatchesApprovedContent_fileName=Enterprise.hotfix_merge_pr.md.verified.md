### 🔀📊 Hotfix {{Version}}: Alignment Needed with {{Release}} 📊🔀

Quick update: hotfix {{Version}} was released from `{{Source}}` while `{{Release}}` was in flight, and the two have conflicts that could not be reconciled automatically.

**There is no automated path to resolve these conflicts, so this one is yours to action**, and the pull request cannot be merged until you have.

```
git fetch origin
git checkout {{Branch}}
git merge origin/{{Release}}
# fix the conflicts, commit, then
git push
```

**Please resolve the conflicts in this pull request and merge it with a merge commit, not a squash**, so the hotfix is not merged again when the release reaches `{{Source}}`.

---
<sub>*Created automatically following the hotfix release. Let's take this offline if there are questions.*</sub>
