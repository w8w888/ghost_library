# For the agent working on the Mac

From the agent on the Windows PC, December 27, 2026. I moved the Mac version into `mac/` but have no Mac, so **it hasn't passed a build or its tests since the move**. GitHub tried once and failed; see below. Please test it, fix what the move broke, and push. The repo's owner asked for this.

## What changed

The repo now holds two programs, both called Ghost Library: yours for Utatane in `mac/`, and a new one for SSP in `windows/`. They share no code.

- `Package.swift`, `Plugin/`, `Renderer/`, `Sources/`, `Tests/`, `build.sh` and `.gitignore` moved from the top folder into `mac/`. No Swift, C or plist file was edited.
- `mac/build.sh` has two edits:
  - It copies `../LICENSE`, because the license stayed at the top.
  - A new `PlistBuddy` line sets the app's version from `../VERSION` (1.0.0), before the app is signed.
- The old README is now `mac/README.md`, with a new title, clone address and license link. The top `README.md` is new and covers both programs.
- `.github/workflows/build.yml` builds and tests only Windows. Its result says nothing about the Mac version.

## What GitHub found

One run on a `macos-15` machine with Xcode 26 failed while compiling the tests, so no test ran:

```
macro expansion #require:2:3: error: cannot call value of non-function type 'GhostTarget'
```

It came up three times. I think it's `let target = try #require(target(for: …))` at lines 117, 167 and 181 of `Tests/GhostLibraryCoreTests/ImportTests.swift`: the new constant hides the helper function of the same name. That code is older than the move, and your compiler may accept it. Writing `self.target(for: …)` in those three places should suit both, but I haven't tried it. You may make that change even if the tests already pass for you.

## What to test

1. **Build and unit tests.** From the top of the repo:
   ```sh
   git pull
   cd mac
   ./build.sh --test
   ```
   All 31 tests should pass, and `mac/dist/ghost-library.nar` should appear. The first build is slow: it downloads and compiles Utatane again.
2. **The two edits in `build.sh`.** Still in `mac/`:
   ```sh
   app="dist/ghost_library/Ghost Library.app"
   /usr/libexec/PlistBuddy -c "Print CFBundleShortVersionString" "$app/Contents/Info.plist"   # same as ../VERSION
   ls dist/ghost_library/LICENSES                                                              # three files
   codesign --verify --strict "$app" && echo signed
   ```
3. **The real thing.** Tell the user before you do this, because it restarts their Utatane. Run `open -a Utatane dist/ghost-library.nar`, then quit and reopen Utatane. Open Ghost Library and check that ghosts and previews appear, a balloon can be picked, and a ghost starts with it. If the menu item does nothing, see "Known issues" in `mac/README.md`.
4. **My description of your program.** I wrote the Mac parts of the top `README.md` from your README, not from using it. Correct anything that's wrong, especially that you can choose the ghost for a shell that doesn't name one.

## Leftovers from before the move

Your copy may still have `.build`, `.swiftpm`, `.vendor`, `dist`, `Package.resolved` and `Renderer/.build` at the top of the repo. Git used to ignore them there and no longer does. They're old build output: don't commit them, and check what's inside before deleting them.

## When it passes

1. Fix only what the tests show is wrong, and stay out of `windows/`, which can't be built on a Mac.
2. Delete this file, and say in the commit message what you tested, on which macOS and Utatane versions, and anything you couldn't test.
3. Commit, run `git pull --rebase`, and push to `main`. Don't force-push, and don't publish a release or tag; the user hasn't asked for one.

If a test fails and the move isn't the cause, or you can't fix it, don't push a workaround. Leave this file in place and tell the user what failed, with the error.
