### 🔀📊 Hotfix {{Version}}: Alignment Needed with {{Release}} 📊🔀

Quick update: hotfix {{Version}} was released from `{{Source}}` while `{{Release}}` was in flight, and the two have conflicts that could not be reconciled automatically.

**There is no automated path to resolve these conflicts, so this one needs a repo or org maintainer to action**, and only one on the bypass list of the ruleset that protects release branches. Please merge the hotfix into `{{Release}}` and push the merge commit straight to it. The merge button on this pull request is not the route.

```
git fetch origin
git checkout {{Release}}
git pull --ff-only
git merge --no-ff origin/{{Branch}}
# fix the conflicts, commit, then
git push origin {{Release}}
```

**Please make it a merge commit, not a squash**, so the hotfix is not merged again when the release reaches `{{Source}}`. GitHub will close this pull request once the push lands.

---
<sub>*Created automatically following the hotfix release. Let's take this offline if there are questions.*</sub>
