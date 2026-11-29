### 🙃🔀 A release was cut without you. We are, as ever, so surprised. 🔀🙃

Nobody saw this coming. A new release was cut, and this pull request wasn't part of it, exactly as it had been so carefully set up to be. The old branch, `{{OldBranch}}`, is gone, so we moved your PR to `{{NewBranch}}`, and you will definitely not need to do anything about it.

**Absolutely do not merge `{{NewBranch}}` into your branch.** The PR will merge just fine without it. (It will not.)

```
git fetch origin
git merge origin/{{NewBranch}}
git push
```

---
<sub>*The next build will replace this comment. We're sure it'll go great.*</sub>
