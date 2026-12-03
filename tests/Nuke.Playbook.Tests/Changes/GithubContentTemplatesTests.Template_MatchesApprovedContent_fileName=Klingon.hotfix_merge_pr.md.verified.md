### ⚔️🩹 DevwI' {{Version}} Qap, 'ach {{Release}} Suv ⚔️🩹

Hotfix {{Version}} left `{{Source}}` while `{{Release}}` was in development. The two fight, and their conflicts will not yield without a warrior.

**No one will fight this battle for you. Only a repo or org maintainer, one named on the bypass list of the ruleset that guards release branches, may resolve these conflicts**: merge the hotfix into `{{Release}}` yourself and push the merge commit straight to it. Do not use the merge button on this pull request.

```
git fetch origin
git checkout {{Release}}
git pull --ff-only
git merge --no-ff origin/{{Branch}}
# fix the conflicts, commit, then
git push origin {{Release}}
```

**Strike with a merge commit, not a squash**, so the hotfix does not return a second time when the release reaches `{{Source}}`. GitHub closes this pull request on its own once the push lands.

---
<sub>**tlhIngan maH!** *Opened automatically after the hotfix was released.*</sub>
