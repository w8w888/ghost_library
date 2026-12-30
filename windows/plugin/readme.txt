Ghost Library
=============

Shows all your ghosts, balloons and free shells as pictures, and opens the one you pick in SSP.


Install
  Drop ghost-library-windows.nar on a ghost in SSP.
  Then right-click the ghost and choose Plugins > Ghost Library.
  Needs Windows 10 or 11. Nothing else has to be installed.

Your folders
  Press "Folders..." to add the folders where you keep your ghosts, or drop a folder on the window. Subfolders are included.
  The first look through a large folder can take several minutes. After that, only new and changed files are opened.
  You can use or close the window meanwhile. What was found so far is kept.
  Nothing in your folders is ever changed. SSP installs from a copy.

Sorting and favorites
  Above the pictures you can choose what to show and how to sort it. Press the button next to it to turn the order around.
  Each tab keeps its own order. Anything without a value, such as a ghost you haven't used, comes last.
    Date published      from ghost_database.xlsx, if it's beside your ghost_library folder. Otherwise it's estimated from
                        the files inside. The details say which, because few authors wrote down when a ghost first came out
    Date added          when the file or folder appeared on this computer
    Last used           when SSP last closed the ghost, or when you last opened it from here
    Times opened        only counts what you open from here
    Size                unpacked
    Poses               how many surfaces its usual shell has
    Amount of dialogue  how large its script files are, a rough guide to how much it says
  Point at a picture and press the star to make it a favorite, or press Ctrl+D. Choose "Favorites" to see only those.

What it can open
  .nar, .zip, .lzh, .rar, .7z and .cab files, .exe files that are really archives, and folders that are already unpacked.
  Each one is recognized by what's inside it, not by its name. Packages inside packages are found too.
  "... packages not shown", at the bottom, lists what was left out and why.

Balloons
  A ghost gets its own balloon when you open it: the one it asks for, or the one that comes with it. If that balloon is a
  separate file in your folders, it's installed too. To keep the balloon you're using, untick "Give each ghost its own balloon".

Folder names
  Old ghosts can't find their own files if Windows isn't set to the language of their folder's name, and then stay invisible.
  Ghost Library installs those to a folder in plain letters, such as "mii" for "みぃ", and puts "folder name changed.txt" in it
  to say what the original name was. The ghost itself keeps its name.

Japanese text
  Some old ghosts don't tell SSP their text is Japanese. If Windows isn't set to Japanese, it comes out as symbols, and SSP's
  charset setting doesn't help. When Ghost Library installs one of those, it adds a small helper, shift_jis.dll, that tells SSP.
  shift_jis.txt beside it, in the ghost's ghost\master folder, explains it and how to undo it. Nothing the ghost says is changed.
  If the symbols come back after the ghost has updated itself from the internet, delete the ghost and install it from here again.

Outfits
  Shells are listed under the ghost they were made for. Pick one, then press the button to open the ghost in it.

Free shells
  Shells that don't name a ghost have their own tab. Pick one, choose an installed ghost to put it on, and it's added to that
  ghost's outfits. The outfits it already has are never overwritten.

Safety
  Ghost Library never runs anything it finds in a package. A ghost can run its own programs once it's open, though, so you're shown
  the list before a ghost with programs inside is installed.
  Anything in a folder named "Careful" can be looked at, but not opened.
  Ghost Library doesn't use the internet.

Keys
  Arrows: move    Enter or double-click: open    Ctrl+F: search    Esc: clear the search    Ctrl+D: favorite    F5: look through the folders again

Its own files
  Settings, favorites and previews are in %LOCALAPPDATA%\GhostLibrary. You can delete that folder when you remove the plugin.
