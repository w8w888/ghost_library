# Ghost Library

A plugin that shows your ghosts and balloons as pictures, and opens the one you pick. There are two versions, one for each of these programs:

| | For | How to use and build it |
|---|---|---|
| Windows | [SSP](https://ssp.shillest.net/) | [windows/plugin/readme.txt](windows/plugin/readme.txt), [windows/README.md](windows/README.md) |
| macOS 14 or later | [Utatane](https://github.com/opera7133/Utatane) | [mac/README.md](mac/README.md) |

Both of them:

- draw previews of ghosts, shells and balloons, using each ghost's own shell and balloon
- give a ghost its own balloon by default
- sort by name, author, dates, last use, size and more, and mark favorites
- open NAR, ZIP, LZH, 7z, RAR, CAB and self-extracting EXE files, going by what's inside and never running anything
- let you choose the ghost for a shell that doesn't name one

They differ in how they reach your files. On Windows you add the folders where you keep ghosts, and everything in them can be browsed before it's installed. Free shells have their own tab. On the Mac you see what's installed, and **Add** brings in more.

They share a name, an icon and a version number (`VERSION`), but no code: the Mac version draws with Utatane's own renderer, and the Windows version has its own and talks to SSP.

## License

[MIT](LICENSE). The Mac version also includes code from Utatane and ZIPFoundation, both MIT.
