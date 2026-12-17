# Contributing to PerfectCup

Thanks for helping. This project follows the
[KofTwentyTwo standards](https://git.kof22.com/KofTwentyTwo/standards); this page is the
short version of what they ask of a contribution.

## Before you start

For anything beyond a small fix, open an issue first so the approach can be agreed
before you invest time. Bug reports, comments, feature requests, and support questions are
welcome on the public Gitea repository at
[git.kof22.com/KofTwentyTwo/PerfectCup.Windows/issues](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows/issues).

Report security vulnerabilities privately according to [SECURITY.md](SECURITY.md). Never
include mug DSK/UDSK values, personal data, or credentials in issues, logs, or screenshots.

## Setup

Prerequisites: Windows 10 1809 or later (with a Bluetooth LE adapter for physical mug testing),
the .NET 10 SDK (`global.json`), and optionally Visual Studio 2026 or Rider. The
[workstation setup](https://git.kof22.com/KofTwentyTwo/standards#set-up-your-machine)
installs everything, including the git hooks' tools. The commands below match CI; run them
before pushing.

```powershell
dotnet restore PerfectCup.Windows.slnx -p:Platform=x64 --locked-mode
dotnet build PerfectCup.Windows.slnx -p:Platform=x64 -warnaserror

# Unit tests, then the 100% line-coverage gate over Core and CLI
dotnet test tests/PerfectCup.Windows.Core.Tests --no-build --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults
dotnet test tests/PerfectCup.Windows.Cli.Tests --no-build --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults
./build/Assert-Coverage.ps1 -ResultsDirectory TestResults -Packages PerfectCup.Windows.Core,perfectcup-windows

# BLE parser fuzz suite (K22-TEST-25)
dotnet test tests/PerfectCup.Windows.Core.Tests --no-build --filter Category=Fuzz

# Run WinUI tests on a private Windows desktop. Ordinary dotnet test skips them.
# Optional: set PERFECTCUP_TEST_IMAGES to a directory for demo window screenshots.
pwsh -NoProfile -File build/Invoke-IsolatedUiTests.ps1

# Style gate (Kingsrook layout, analyzers, naming; build the WinUI project directly for x64 first)
dotnet build src/PerfectCup.Windows/PerfectCup.Windows.csproj -p:Platform=x64 -warnaserror --no-restore
$env:Platform = 'x64'
dotnet format PerfectCup.Windows.slnx --verify-no-changes --severity warn --no-restore
Remove-Item Env:Platform

# PowerShell tooling gate (install PSScriptAnalyzer 1.25.0 and Pester 5.7.1 once)
Import-Module PSScriptAnalyzer -RequiredVersion 1.25.0
foreach ($file in Get-ChildItem -LiteralPath build, .gitea/scripts -Recurse -File | Where-Object Extension -In '.ps1', '.psm1', '.psd1') {
  Invoke-ScriptAnalyzer -Path $file.FullName -Settings ./PSScriptAnalyzerSettings.psd1 -IncludeRule PSUseCorrectCasing -EnableExit
  Invoke-ScriptAnalyzer -Path $file.FullName -Settings ./PSScriptAnalyzerSettings.psd1 -ExcludeRule PSUseCorrectCasing -EnableExit
}
Import-Module Pester -RequiredVersion 5.7.1
Invoke-Pester -Path build/Assert-Coverage.Tests.ps1, build/ReleaseSigning.Tests.ps1, build/Distribution.Tests.ps1 -CI
```

`dotnet format` (without `--verify-no-changes`) fixes layout, `var` use, usings, and
line endings. Two Kingsrook rules it cannot apply are checked in review: three blank
lines between members, and a header comment on every type and method (Rider and
ReSharper apply the blank lines from `.editorconfig`). Changing a package version means
updating `Directory.Packages.props` and committing the regenerated `packages.lock.json`
files (`dotnet restore PerfectCup.Windows.slnx -p:Platform=x64 --force-evaluate`).

Install the git hooks once per clone (the hook configuration comes from
[KofTwentyTwo/standards](https://git.kof22.com/KofTwentyTwo/standards/src/branch/main/configs/pre-commit)):

```sh
pre-commit install --hook-type pre-commit --hook-type commit-msg
```

## Workflow

1. Branch from `main` with a short-lived topic branch named `<type>/<short-description>`,
   for example `feat/travel-mug-volume` or `fix/42-scan-timeout`.
2. Commit with [Conventional Commits](https://www.conventionalcommits.org/en/v1.0.0/)
   (`feat: ...`, `fix(ble): ...`). Every commit is **signed** and **signed off**:
   `git commit -S -s` (see *Sign-off* below).
3. Open a pull request against `main` on
   [git.kof22.com/KofTwentyTwo/PerfectCup.Windows](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows).
   Its title must itself be a Conventional Commit header: pull requests are **squash-merged**,
   so the title becomes the commit message on `main`.
4. Every required check must pass, and every review thread must be resolved, before the
   pull request merges.

## What makes a contribution acceptable

- The build has **zero warnings**, and the format gate is clean.
- New behavior has tests; a bug fix has a test that fails without the fix.
- Line coverage of `PerfectCup.Windows.Core` and `perfectcup-windows` (CLI) stays at **100%**.
  Logic goes in `PerfectCup.Windows.Core`; the WinUI project holds views and framework plumbing
  only ([ADR-0001](docs/adr/0001-adopt-the-windows-desktop-reference-architecture.md)).
- User-visible changes update the docs in the same pull request; attack-surface changes
  update the [threat model](docs/security/threat-model.md).
- No secrets, credentials, DSK/UDSK values, or personal data, ever.
- New dependencies are justified in the pull request description (`K22-DEP-01`).

## Checks that gate a merge

All CI/CD runs exclusively on Gitea (`git.kof22.com`) via `.gitea/workflows/build.yaml`:

| Check | What it verifies |
| --- | --- |
| `build / windows` | Locked restore, zero-warning build, `dotnet format --verify-no-changes --severity warn`, Core + CLI unit tests, **100% Core + CLI line coverage gate**, BLE parser fuzz suite (`K22-TEST-25`), pinned `PSScriptAnalyzer 1.25.0`, and pinned `Pester 5.7.1` script boundary tests |
| `build / lint` | `yamllint` across workflow YAML and JSON syntax validation (`global.json`, `docs/security/assurance.json`) |
| Signed commits & DCO | Every commit is GPG/SSH-signed and carries a matching `Signed-off-by:` trailer (`git commit -S -s`) |

## Sign-off (Developer Certificate of Origin)

By signing off a commit you certify the
[Developer Certificate of Origin 1.1](https://developercertificate.org/): that you wrote
the change, or otherwise have the right to submit it under the project's license.
`git commit -s` appends the sign-off:

```text
Signed-off-by: Your Name <your.email@example.com>
```

The name and email must match the commit author. To add missing sign-offs to a branch,
run `git rebase --signoff main` and force-push the branch.

## AI-assisted contributions

AI coding tools are welcome. You remain the author: you must understand, test, and be
able to explain every line you submit, and you sign it off as your own. Note substantial
AI assistance in the pull request description.
Include a `Co-Authored-By:` trailer naming the model for significant AI contributions
(`K22-AGENT-40` / `K22-AI-02`).

## License

By contributing, you agree that your contributions are licensed under the project's
[MIT License](LICENSE).
