### 🎩🩹 Hotfix {{Version}} has a problem getting into {{Release}}, pal 🩹🎩

The fix for the job went out of `{{Source}}` as {{Version}} while `{{Release}}` was still being put together, and now the two have conflicts neither side will back down on.

**Nobody else is going to clean this mess up, except a repo or org maintainer, and only one who's on the bypass list of the ruleset guarding release branches**: merge the hotfix into `{{Release}}` and push the merge commit straight to it. Don't touch the merge button on this pull request.

```
git fetch origin
git checkout {{Release}}
git pull --ff-only
git merge --no-ff origin/{{Branch}}
# fix the conflicts, commit, then
git push origin {{Release}}
```

**Make it a merge commit, not a squash**, so nobody has to do the same job twice when the release reaches `{{Source}}`. GitHub closes this pull request on its own once the push lands.

---
<sub>*Opened automatically once the hotfix was out. Keep it quiet.*</sub>
