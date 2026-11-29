### 🎩🩹 Hotfix {{Version}} has a problem getting into {{Release}}, pal 🩹🎩

The fix for the job went out of `{{Source}}` as {{Version}} while `{{Release}}` was still being put together, and now the two have conflicts neither side will back down on.

**Nobody else is going to clean this mess up. You have to resolve the conflicts yourself**, and this pull request is going nowhere until you have.

```
git fetch origin
git checkout {{Branch}}
git merge origin/{{Release}}
# fix the conflicts, commit, then
git push
```

**Settle the conflicts in this pull request, then merge it with a merge commit, not a squash**, so nobody has to do the same job twice when the release reaches `{{Source}}`.

---
<sub>*Opened automatically once the hotfix was out. Keep it quiet.*</sub>
