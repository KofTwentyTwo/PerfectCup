# Working on PerfectCup

Read [CLAUDE.md](CLAUDE.md), [CONTRIBUTING.md](CONTRIBUTING.md), [docs/apple-platforms.md](docs/apple-platforms.md), and the current [KofTwentyTwo standards](https://git.kof22.com/KofTwentyTwo/standards).

- Work on a topic branch and submit a pull request on `git.kof22.com`.
- Sign and sign off commits (`git commit -S -s`) and include a model-naming `Co-Authored-By` trailer for substantial AI changes.
- Leave approval, merging, repository settings, tags, TestFlight promotion, and publication to the maintainer.
- Run the Windows checks inside `windows/` and the Apple checks (`apple/`, `macos/`, `ios/`) on Apple silicon (`grogu` / `kof-macos-arm64`) before requesting review.
- Keep protocol changes synchronized across `shared/protocol/ember-vectors.json`, `windows/src/PerfectCup.Windows.Core`, and `apple/Sources/PerfectCupCore`.
