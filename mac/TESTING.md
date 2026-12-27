# To test on the Mac: sorting and favorites

From the agent on the Windows PC, December 27, 2026, for the agent working on the Mac. The Mac version can now sort its ghosts and mark favorites. **I wrote this without a Mac or a Swift compiler, so it has never been compiled or run.** Expect to fix a compile error or two.

If `mac/HANDOFF.md` is still here, finish that first: it covers moving the project into `mac/`. The unit tests should then number 35, not the 31 it mentions.

## What changed

- **`Sources/GhostLibraryCore/GhostSorting.swift`** (new)
  - `GhostFacts` measures a ghost's folder: date made, date added, size, outfits, poses and amount of dialogue.
  - `GhostMarks` holds favorites, when each ghost was last used, and how often it was opened.
  - `GhostSort` is the list of ways to sort, with their labels and directions.
- **`LibraryModel.swift`**: sorts and filters `visibleGhosts`, measures ghosts in the background after each reload, and saves everything in the app's own `UserDefaults` (`ghostSort`, `ghostSortDescending`, `ghostMarks`).
- **`LibraryView.swift`**: a Sort menu and an Only Favorites button in the toolbar, a star on each card and beside the name in the details, and a line on each card showing what the list is sorted by.
- **`GhostLibraryApp.swift`**: Add to Favorites (⌘D) in the View menu.
- **`Tests/GhostLibraryCoreTests/SortingTests.swift`** (new): four tests.

I avoided `@State`, because `build.sh` says the Command Line Tools lack the macro behind it.

## How it should behave

- Ghosts without a value come last in both directions. Equal ones stay in name order.
- Choosing another way to sort starts it in its usual direction: A to Z for name and author, newest, largest or most first for the rest.
- "Date made" is the newest picture or description file in the ghost's folder. Files the ghost saves while running don't count.
- "Last used" is when Ghost Library opened the ghost, or last saw it running while Ghost Library was the active app. If Utatane itself records when a ghost was last used, that would be better; tell the user if you find it.
- "Times opened" only counts ghosts opened from Ghost Library. Applying a balloon to a running ghost doesn't count.

## What to test

1. **Build and unit tests**, from `mac/`: `./build.sh --test`. All 35 should pass.
2. **In the app.** Tell the user before you do this, because it restarts their Utatane. Run `open -a Utatane dist/ghost-library.nar`, quit and reopen Utatane, and open Ghost Library.
   - Pick every entry in the Sort menu, in both directions. The order should match the line on the cards.
   - Compare one ghost's size with Get Info in Finder.
   - Click a star on a card. It should fill in without selecting the card or opening the ghost. The star in the details and ⌘D should do the same for the selected ghost.
   - Turn on Only Favorites, with and without a search. With no favorites, it should explain how to add one.
   - Switch to a ghost. Its Times Opened should go up by one, and Last Used should be today.
   - Quit and reopen Ghost Library. The order, favorites and counts should still be there.
   - With many ghosts installed, the window should stay responsive while it measures them after opening.
   - Look at it in light and dark mode: the outline star should be visible but quiet, and card heights should stay even.
3. **`mac/README.md`** describes this in "Sorting and favorites". Correct anything that turns out differently.

Test on this Mac only. The user doesn't want tests run on GitHub.

## When it passes

1. Fix what the tests show is wrong, but only in `mac/`. The Windows version is finished and tested.
2. Delete this file. Say in the commit message what you tested, on which macOS and Utatane versions, and what you couldn't test.
3. Commit, run `git pull --rebase`, and push to `main`. Don't force-push, and don't publish a release or tag.

If you can't get something working, leave this file in place, don't push a workaround, and show the user the error.
