### ⚔️🩹 DevwI' {{Version}} Qap, 'ach {{Release}} Suv ⚔️🩹

Hotfix {{Version}} left `{{Source}}` while `{{Release}}` was in development. The two fight, and their conflicts will not yield without a warrior.

**No one will fight this battle for you. You have to resolve the conflicts yourself**, and this pull request cannot be merged until you have.

```
git fetch origin
git checkout {{Branch}}
git merge origin/{{Release}}
# fix the conflicts, commit, then
git push
```

**Settle the conflicts in this pull request, then merge it with a merge commit, not a squash**, so the hotfix does not return a second time when the release reaches `{{Source}}`.

---
<sub>**tlhIngan maH!** *Opened automatically after the hotfix was released.*</sub>
