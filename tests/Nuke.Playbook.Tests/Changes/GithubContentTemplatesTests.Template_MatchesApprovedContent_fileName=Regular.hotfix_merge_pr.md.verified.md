### 🚑🔀 Hotfix {{Version}} needs a hand getting into {{Release}} 🔀🚑

Hotfix {{Version}} was released from `{{Source}}` while `{{Release}}` was in development, and the two have conflicts that cannot be merged automatically.

**Nobody else is going to resolve these conflicts, and only a repo or org maintainer on the bypass list of the ruleset that protects release branches can**: merge the hotfix into `{{Release}}` yourself and push the merge commit straight to it. Do not use the merge button on this pull request.

```
git fetch origin
git checkout {{Release}}
git pull --ff-only
git merge --no-ff origin/{{Branch}}
# fix the conflicts, commit, then
git push origin {{Release}}
```

**Make it a merge commit, not a squash**, so the hotfix is not merged again when the release reaches `{{Source}}`. GitHub closes this pull request on its own once the push lands.

---
<sub>*Opened automatically after the hotfix was released.*</sub>
