# Ghost Library for Utatane (macOS)

A plugin for [Utatane](https://github.com/opera7133/Utatane) that shows your installed ghosts with previews and lets you pick a balloon before starting one.

- Previews are drawn by Utatane's own renderer, using the shell each ghost will start with. If a ghost starts invisible, its first full pose is shown.
- The balloon menu starts on the ghost's default balloon: the one it names, or else the one that came in its package. If there is neither, or it isn't installed, the default is the one Utatane falls back to, and the window says so.
- **Switch to Ghost** replaces the current ghost, **Call Alongside** adds one, and **Apply Balloon** changes the balloon of a ghost that is already running.
- **Add** (⌘O, or drop files on the window) brings in ghosts, shells, balloons and more from archives or folders.

## Sorting and favorites

The Sort menu in the toolbar orders the ghosts by name, author, date made, date added, last used, times opened, size, outfits, poses, amount of dialogue or favorites, in either direction. Ghosts without a value come last. Each card shows the value it's sorted by.

- **Date Made** is the newest picture or description file in the ghost's folder.
- **Last Used** and **Times Opened** come from Ghost Library itself, so they start empty.
- **Amount of Dialogue** is the size of the ghost's script files, a rough guide to how much it says.

Click the star on a ghost, or press ⌘D, to make it a favorite. The star in the toolbar shows only favorites.

## Adding content

Choose any mix of files and folders. Ghost Library looks inside, works out what each thing is, and lists it with a preview before anything is installed.

| | |
|---|---|
| Archives | NAR, ZIP, LZH, 7z, RAR, CAB, tar, and self-extracting EXE. Archives inside archives are opened too, so a whole collection can be added at once. |
| Folders | One ghost, a folder of ghosts, or an SSP folder. |
| Content | Ghosts, shells, balloons, ghost add-ons (supplements), plugins, headlines and calendars. |

- **Unpacked ghosts and balloons** can stay where they are or be copied into Utatane. Staying put adds the folder to Utatane's own list, which the Folders button shows. Archives are always unpacked into Utatane's library.
- **Shells and add-ons** go into the ghost they name. If that ghost isn't found, or several ghosts fit (many share a character such as さくら), you choose from a searchable list.
- **Balloons bundled with a ghost** are installed with it and become its default, unless you already chose another.
- **Unfinished outfits.** Some ghosts ship an outfit folder with only a few files, to be completed by a separate download. Adding that shell fills in what's missing and keeps the files already there.
- **Plugins, headlines and calendars** start unticked. Plugins and some headlines run their own code.
- Utatane identifies ghosts and balloons by folder name, so two that use the same one can't both be installed. The list says which one is in the way.
- Installed ghosts, shells and balloons are never overwritten. To replace a ghost, remove the old one in Utatane first. The exception is a ghost add-on, which exists to change its ghost: if it would replace the ghost's own files, it starts unticked and the list says how many.
- Ghosts from before the `ghost/master` layout are recognized, but Utatane can't run them.

Type comes from `install.txt`, then `descript.txt`, then the files themselves. Utatane loads its library when it opens, so starting something new needs one restart, which Ghost Library offers.

## Install

Requires macOS 14 or later, Utatane, and the Command Line Tools with Swift 6.2 or later.

```sh
git clone https://github.com/w8w888/ghost_library.git
cd ghost_library/mac
./build.sh          # or ./build.sh --test
open -a Utatane dist/ghost-library.nar
```

Then **quit and reopen Utatane**, and choose Plugins → Ghost Library from a ghost's right-click menu.

To update, do the same again: the new version replaces the old one and keeps your favorites and sorting.

You can also open the window without the menu, and keep it in the Dock:

```sh
open "$HOME/Library/Application Support/Utatane/Plugins/ghost_library/Ghost Library.app"
```

The build is signed only for the Mac it was made on. Sharing the NAR would need a Developer ID signature and notarization.

## Known issues in Utatane 0.2.27

Both were seen on macOS 27.2 and come from Utatane itself.

- After a NAR is opened from Finder or with `open`, Utatane ignores requests to switch ghosts until it restarts. Ghost Library notices after about eight seconds and offers to restart Utatane with the ghost and balloon you chose. Calling a ghost is not affected.
- `\![raiseplugin,Ghost Library,OnMenuExec]` fails with the reason `disabled` although the plugin is loaded. The menu item may be affected too. If it does nothing, open the window directly as shown above.

## How it works

`libghostlibrary.dylib` handles the menu item and opens `Ghost Library.app`, which is bundled in the plugin. The app talks to Utatane over its local SSTP port (9801).

Before starting a ghost, it saves your balloon choice in Utatane's preferences, in the same place Utatane keeps it, so the ghost's first words use the right balloon. If Utatane doesn't pick that up, the balloon is changed by script instead.

`build.sh` downloads the Utatane v0.2.27 source to `.vendor/`. When moving to a newer version, check the keys in `UtatanePreferences.swift` and the commands in `UtataneBridge.swift`.

## License

[MIT](../LICENSE). The build includes code from Utatane and ZIPFoundation, both MIT; their licenses are copied into the plugin.
