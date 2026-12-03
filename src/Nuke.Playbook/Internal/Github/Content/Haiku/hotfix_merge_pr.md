### 🍃 A hotfix waits 🍃

Hotfix {{Version}} is out
`{{Release}}` has conflicts with it
Please settle them here

Nobody else will
Resolve these conflicts for you
A maintainer must

One on the bypass list
Merge the hotfix into `{{Release}}`
Push it straight there

```
git fetch origin
git checkout {{Release}}
git pull --ff-only
git merge --no-ff origin/{{Branch}}
# fix the conflicts, commit, then
git push origin {{Release}}
```

A merge commit, not a squash
So the hotfix won't reach `{{Source}}` twice
The push closes this PR

---
<sub>opened by itself, once the hotfix was released</sub>
