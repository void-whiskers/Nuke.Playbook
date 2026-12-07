Image scan: dotnet-base-8
Failure
❌ Grype: 7 vulnerabilities, some of them fail the build
⚠️ `ghcr.io/void-whiskers/dotnet-base-8:2.0.0-pull-33.3`: 1 CRITICAL, 1 HIGH, 2 MEDIUM, 1 LOW, 1 NEGLIGIBLE, 1 UNKNOWN (Grype)

| Severity | Vulnerability | Package | Fixed in |
| --- | --- | --- | --- |
| 🟥 Critical | [CVE-2026-5450](https://nvd.nist.gov/vuln/detail/CVE-2026-5450) | libc6 2.36-9 | 2.36-10 |
| 🟧 High | [CVE-2025-6020](https://nvd.nist.gov/vuln/detail/CVE-2025-6020) | libpam0g 1.5.2 | - |
| 🟨 Medium | [CVE-2026-100](https://nvd.nist.gov/vuln/detail/CVE-2026-100) | zlib1g 1.2.13 | - |
| 🟨 Medium | [CVE-2026-101](https://nvd.nist.gov/vuln/detail/CVE-2026-101) | tar 1.34 | - |
| 🟦 Low | [CVE-2026-102](https://nvd.nist.gov/vuln/detail/CVE-2026-102) | bash 5.2 | - |
| ⬜ Negligible | [CVE-2026-103](https://nvd.nist.gov/vuln/detail/CVE-2026-103) | gzip 1.12 | - |
| ⬛ Unknown | X-1 | sed 4.9 | - |