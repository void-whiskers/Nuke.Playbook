### 🐴🩹 Hotfix {{Version}}: The Merge That Wouldn't... 🩹🐴

*Chapter Five: The Conflict*

*(I'm fine, it's just a lot of red lines, I'm fine)*

Hotfix {{Version}} was released from `{{Source}}` while `{{Release}}` was in development... and now they have conflicts... and I couldn't do it alone...

**Nobody else can resolve these conflicts... it has to be a repo or org maintainer**... and only one on the bypass list of the ruleset that protects release branches... please merge the hotfix into `{{Release}}` yourself and push the merge commit straight to it... please don't use the merge button on this pull request...

```
git fetch origin
git checkout {{Release}}
git pull --ff-only
git merge --no-ff origin/{{Branch}}
# fix the conflicts, commit, then
git push origin {{Release}}
```

**Please make it a merge commit, not a squash**, so the hotfix doesn't come back again when the release reaches `{{Source}}`... GitHub will close this pull request on its own once the push lands...

---
<sub>*Ellipses intentional. Opened automatically, and I'll be here.*</sub>
