### 🦌🩹 Hotfix {{Version}} has met an obstacle on the way to {{Release}} 🩹🦌

*Here, on the path between `{{Source}}` and `{{Release}}`, a fresh hotfix has been released and finds the way blocked. The two have conflicts that nature alone will not resolve.*

**The conflicts will not resolve themselves. A repo or org maintainer must tend to them, and only one on the bypass list of the ruleset that protects release branches**: merge the hotfix into `{{Release}}` and push the merge commit straight to it. The merge button on this pull request is not the way through.

```
git fetch origin
git checkout {{Release}}
git pull --ff-only
git merge --no-ff origin/{{Branch}}
# fix the conflicts, commit, then
git push origin {{Release}}
```

**Make it a merge commit, not a squash**, so the hotfix does not wander through a second time when the release reaches `{{Source}}`. GitHub closes this pull request on its own once the push lands.

---
<sub>*Opened by itself, as these things are, once the hotfix was released.*</sub>
