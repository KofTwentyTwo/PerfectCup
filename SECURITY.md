# Security Policy

## Reporting a vulnerability

**Do not open a public issue for a security problem.**

Report it privately through GitHub's
[private vulnerability reporting](https://github.com/KofTwentyTwo/PerfectCup.Windows/security/advisories/new)
(the mirror repository's **Security** tab, then **Report a vulnerability**). That is the only
private reporting channel. For general bugs, comments, and support questions, use the public
Gitea repository at
[git.kof22.com/KofTwentyTwo/PerfectCup.Windows/issues](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows/issues).

Security contact: **James Maes**, maintainer (reached through the private reporting link
above).

Please include the affected version, how to reproduce it, and the impact you see. The
app's attack surface is described in its
[threat model](docs/security/threat-model.md).

## What to expect

KofTwentyTwo follows coordinated vulnerability disclosure. Timeframes are counted
from the day the report arrives and come from the
[KofTwentyTwo security program](https://git.kof22.com/KofTwentyTwo/standards/src/branch/main/policies/security-program.md)
(targets until the standards reach v1.0.0, commitments from then on):

| Step | Target |
| --- | --- |
| Acknowledge the report | 7 days |
| Assess it: confirm or reject, with a severity | 14 days |
| Release a fix for a CRITICAL vulnerability | 7 days |
| Release a fix for a HIGH vulnerability | 30 days |
| Release a fix for a MEDIUM vulnerability | 90 days |
| Release a fix for a LOW vulnerability | The next release |
| Publish the advisory (GitHub Security Advisory, CVE where applicable) | When the fix ships, or 90 days after the report, whichever comes first |

Reporters are credited in the advisory unless they ask not to be.

## Supported versions

| Version | Security fixes |
| --- | --- |
| Latest minor release | Yes |
| Older | No; update in place with **Help → Check for updates**, or install the latest release |

Only the latest minor release receives fixes; a line stops receiving security fixes when
the next minor version is released. After a new major version, the previous major's last
minor receives security fixes for 6 months.

## Code signing

Public Windows releases require Authenticode signing of every owned shipped binary,
installer (`Setup.exe` and per-user `.msi`), portable archive, and CLI executable via
Azure Artifact Signing (dedicated Entra signing app via `EnvironmentCredential`, SHA-256,
RFC 3161 timestamp). Publication fails closed when signing configuration or final signature
verification fails; see [docs/release-signing.md](docs/release-signing.md).

Verify final signatures and `SHA256SUMS` as described in the
[README](README.md#verifying-a-release). All releases are built, signed, and published
exclusively on Gitea (`https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows/releases`).

## Published vulnerabilities

Fixed vulnerabilities are published as
[GitHub Security Advisories](https://github.com/KofTwentyTwo/PerfectCup.Windows/security/advisories).
