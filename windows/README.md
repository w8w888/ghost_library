# Ghost Library for SSP (Windows)

How to use it: [plugin/readme.txt](plugin/readme.txt). This page is for working on the code.

## Build

`./build.sh` makes `build/ghost-library-windows.nar`; `./build.sh tests` makes the test programs. It needs WSL or Git Bash. The menu is compiled with the
C# compiler that comes with Windows, and the DLL with Zig (`python3 -m venv .tools && .tools/bin/pip install ziglang`).

## Parts

- `plugin/ghost_library.c`: the 32-bit DLL SSP loads. It opens the menu and saves what SSP reports about its folders.
- `app/Box.cs`: opens packages by content, never by name. `app/Finder.cs`: decides what's inside.
- `app/Shell.cs`, `app/Balloon.cs`, `app/Pic.cs`: draw the previews.
- `app/Library.cs`: scanning and its cache. `app/Ssp.cs`: installing and switching. `app/Window.cs`: the window.
- `tests/Check.cs` opens the window off screen and saves pictures of it. `tests/Drive.cs` works a running SSP: use a copy, not your own.

## Worth knowing

- SSP ignores install and change commands in ordinary SSTP messages. They need the ghost's ID from SSP's shared list (Owned SSTP).
- Inside quotes in a script tag, SSP takes `\`, `%` and `]` as they are, so don't escape them. `"]` still ends the tag, so a name with both is refused.
- Many free shells install to `master`, the ghost's usual look. They get a folder of their own instead (`PutOn` in `app/Ssp.cs`).
- Read `SakuraUnicode`, not `Sakura`: the old list loses Japanese names when Windows isn't set to Japanese.
- Run test programs from a Windows folder; they stall when started from a WSL one.
