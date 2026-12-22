# Repository Cutover & Publishing Runbook

This runbook completes the cutover from the legacy `KofTwentyTwo/PerfectCup` (private EmberMate fork) and `KofTwentyTwo/PerfectCup.Windows` repositories into the single unified public repository **`KofTwentyTwo/PerfectCup`**, matching the `KofTwentyTwo/Unda22` publishing pipeline.

## 1. Archive Legacy `KofTwentyTwo/PerfectCup` (Gitea & GitHub)

Because agents do not mutate repository settings or rename/delete repositories (K22 standards), run these owner actions in Gitea (`git.kof22.com`) and GitHub (`github.com`):

1. On **Gitea** (`https://git.kof22.com/KofTwentyTwo/PerfectCup/settings`):
   - Rename `KofTwentyTwo/PerfectCup` -> `KofTwentyTwo/PerfectCup-legacy` and mark it **Archived** (keep private or preserve for historical reference).
2. On **GitHub** (`https://github.com/KofTwentyTwo/PerfectCup/settings`):
   - Rename `KofTwentyTwo/PerfectCup` -> `KofTwentyTwo/PerfectCup-legacy` and mark it **Archived**.

## 2. Create Public `KofTwentyTwo/PerfectCup` & Push Unified Monorepo

1. Create a new **public** repository `KofTwentyTwo/PerfectCup` on **Gitea** (`git.kof22.com`) with description:
   > `Monitor, control, and inspect your Ember Bluetooth LE smart mug on Windows, macOS, iPhone, and iPad.`
2. Create an empty **public** repository `KofTwentyTwo/PerfectCup` on **GitHub** (`github.com/KofTwentyTwo/PerfectCup`) with description:
   > `Monitor, control, and inspect your Ember Bluetooth LE smart mug on Windows, macOS, iPhone, and iPad. Read-only mirror. Source and issues at https://git.kof22.com/KofTwentyTwo/PerfectCup`
3. In Gitea `KofTwentyTwo/PerfectCup` settings:
   - Configure a **Push Mirror** to `https://github.com/KofTwentyTwo/PerfectCup.git` (sync on commit).
   - Enable branch protection on `main` (require signed commits + CI checks: `windows`, `apple`, `security`, `lint`) and tag protection on `v*` (maintainer allowlist).
   - Verify org-level Azure Artifact Signing variables & `AZURE_CLIENT_SECRET` are inherited by `KofTwentyTwo/PerfectCup`.
4. From this local workspace, sign-commit and push `main`:
   ```powershell
   git remote add origin ssh://git@git.kof22.com:22/KofTwentyTwo/PerfectCup.git
   git commit -S -s -m "feat: unify Windows, macOS, and iOS sub-projects into PerfectCup monorepo"
   git push -u origin main
   ```

## 3. Cut First Unified Release (`v0.4.0`)

1. Wait for `build.yaml` (`windows`, `apple`, `security`, `lint`) to go green on `main`.
2. Push signed tag `v0.4.0`:
   ```powershell
   git tag -s v0.4.0 -m "v0.4.0"
   git push origin v0.4.0
   ```
3. Watch `release.yaml` publish:
   - Signed Windows `Setup.exe`, `.msi`, Portable ZIP, Velopack feed, CLI ZIP, CycloneDX 1.6 SBOMs, `SHA256SUMS`
   - Automated Scoop bucket PR (`packaging/v0.4.0`) updating `bucket/perfectcup-windows.json` and `bucket/perfectcup-windows-cli.json`
   - macOS arm64 DMG (`PerfectCup-0.4.0-macos-arm64.dmg`) + `SHA256SUMS-macos`
4. Review and merge the automated Scoop bucket PR.

## 4. Publish Remaining Channels (Unda22 Parity)

- **Homebrew Cask (`KofTwentyTwo/homebrew-tap`)**:
  ```powershell
  pwsh -NoProfile -File ./tools/New-HomebrewCask.ps1 -Version 0.4.0 -Sha256 <DMG_SHA256> -OutputPath R:\Git.Local\KofTwentyTwo\homebrew-tap\Casks\perfectcup.rb
  ```
  Commit & PR `Casks/perfectcup.rb` in `KofTwentyTwo/homebrew-tap`.
- **Apple TestFlight / App Store Connect**:
  Register App ID `com.kof22.perfectcup.mobile` on the James Maes Apple Developer team, then on **Grogu**:
  ```sh
  APPLE_TEAM_ID=<TEAM_ID> bash ios/scripts/ios-archive.sh 0.4.0 1
  ```
  Upload the exported `.ipa` to TestFlight (`James Only` -> `Private Preview`), verify on physical iPhone & iPad.
- **Kof22 Website (`Website-Content`)**:
  Copy `docs/publishing/website-project.md` to `R:\Git.Local\KofTwentyTwo\Website-Content\projects\perfectcup\project.md` (along with screenshots from `docs/screenshots/`) and publish through `Website-Publisher`.
- **KofTwentyTwo Standards (`standards/MAINTAINERS.md`)**:
  Add row:
  `| [PerfectCup](https://git.kof22.com/KofTwentyTwo/PerfectCup) | Ember Bluetooth LE smart mug monitor and controller for Windows, macOS, iPhone, and iPad | Product | Signed Windows releases live; macOS & iOS TestFlight in progress |`
  and register the Gitea-only CI/CD forge exception in `standards/exceptions/register.md`.
- **Archive `KofTwentyTwo/PerfectCup.Windows`**:
  Add a migration notice to `PerfectCup.Windows/README.md` pointing to `https://git.kof22.com/KofTwentyTwo/PerfectCup` and archive `PerfectCup.Windows` on Gitea & GitHub (after verifying `v0.3.1` users can upgrade smoothly or install `v0.4.0` from `PerfectCup`).
