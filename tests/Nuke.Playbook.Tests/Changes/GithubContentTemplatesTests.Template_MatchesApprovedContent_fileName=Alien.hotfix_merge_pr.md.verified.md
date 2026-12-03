### 👽🩹 ZRTHV-TRANSMISSION: HOTFIX {{Version}} KESS'VORN {{Release}} 🩹👽

`SKREE. Vorn'thuun {{Version}} ka'sorik. Ss'orik {{Release}} GRAK-conflict.`

*[TRANSLATION MATRIX: 87% CONFIDENCE]* Hotfix {{Version}} was released from `{{Source}}` while `{{Release}}` was in development, and the two have conflicts.

**No machine will resolve these conflicts. A repo or org maintainer has to, and only one on the bypass list of the ruleset that protects release branches**: merge the hotfix into `{{Release}}` yourself and push the merge commit straight to it. Do not use the merge button on this pull request.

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
<sub>⟁ *Opened automatically. We do not hold this against you.* ⟁</sub>
