### 🍃 A hotfix waits 🍃

Hotfix {{Version}} is out
`{{Release}}` has conflicts with it
Please settle them here

Nobody else will
Resolve these conflicts for you
Do it yourself, then:

```
git fetch origin
git checkout {{Branch}}
git merge origin/{{Release}}
# fix the conflicts, commit, then
git push
```

Merge it with a merge commit
Not a squash, so the hotfix
Won't reach `{{Source}}` twice

---
<sub>opened by itself, once the hotfix was released</sub>
