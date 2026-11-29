### 🦌🩹 Hotfix {{Version}} has met an obstacle on the way to {{Release}} 🩹🦌

*Here, on the path between `{{Source}}` and `{{Release}}`, a fresh hotfix has been released and finds the way blocked. The two have conflicts that nature alone will not resolve.*

**The conflicts will not resolve themselves. You have to resolve them yourself**, and the pull request cannot be merged until you have.

```
git fetch origin
git checkout {{Branch}}
git merge origin/{{Release}}
# fix the conflicts, commit, then
git push
```

**Resolve the conflicts in this pull request, then merge it with a merge commit, not a squash**, so the hotfix does not wander through a second time when the release reaches `{{Source}}`.

---
<sub>*Opened by itself, as these things are, once the hotfix was released.*</sub>
