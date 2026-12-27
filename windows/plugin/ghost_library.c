// The part SSP loads. It opens GhostLibrary.exe when "Ghost Library" is chosen in SSP's plugin menu, and saves
// four things SSP reports, as they are, in files the menu reads: the ghost folders, the balloon folders,
// the last finished installation and the ghost the menu was opened from. Everything else is ignored.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define EXPORT __declspec(dllexport)
static HINSTANCE self;

BOOL WINAPI DllMain(HINSTANCE h, DWORD why, LPVOID reserved)
{
    (void)reserved;
    if (why == DLL_PROCESS_ATTACH) { self = h; DisableThreadLibraryCalls(h); }
    return TRUE;
}

// The full path of a file next to this DLL. The folder may have any name, so it's asked for in Unicode.
static BOOL beside(const wchar_t *name, wchar_t *path, DWORD room)
{
    DWORD n = GetModuleFileNameW(self, path, room);
    if (n == 0 || n >= room) return FALSE;
    while (n > 0 && path[n - 1] != L'\\') n--;
    if (n + lstrlenW(name) + 1 > room) return FALSE;
    lstrcpyW(path + n, name);
    return TRUE;
}

static void save(const wchar_t *name, const char *data, DWORD size)
{
    wchar_t path[1024], part[1024];
    DWORD done = 0;
    if (!beside(name, path, 1000)) return;
    lstrcpyW(part, path);
    lstrcatW(part, L".part");
    HANDLE f = CreateFileW(part, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (f == INVALID_HANDLE_VALUE) return;
    BOOL ok = WriteFile(f, data, size, &done, NULL) && done == size;
    CloseHandle(f);
    if (ok) MoveFileExW(part, path, MOVEFILE_REPLACE_EXISTING);     // so the menu never reads half a file
    else DeleteFileW(part);
}

static BOOL open_window(void)
{
    wchar_t exe[1024], line[1100];
    STARTUPINFOW s;
    PROCESS_INFORMATION p;
    if (!beside(L"GhostLibrary.exe", exe, 1024)) return FALSE;
    wsprintfW(line, L"\"%s\"", exe);
    ZeroMemory(&s, sizeof s);
    s.cb = sizeof s;
    AllowSetForegroundWindow(ASFW_ANY);         // if the menu is already open, it may come to the front
    if (!CreateProcessW(exe, line, NULL, NULL, FALSE, 0, NULL, NULL, &s, &p)) return FALSE;
    CloseHandle(p.hThread);
    CloseHandle(p.hProcess);
    return TRUE;
}

// Whether the request's ID is exactly this. Header names are matched as SSP writes them.
static BOOL is(const char *r, long len, const char *id)
{
    int n = lstrlenA(id);
    for (long i = 0; i + 6 + n < len; i++)
        if (r[i] == '\n' && r[i + 1] == 'I' && r[i + 2] == 'D' && r[i + 3] == ':')
        {
            long at = i + 4;
            while (at < len && r[at] == ' ') at++;
            if (at + n >= len) return FALSE;
            for (int k = 0; k < n; k++) if (r[at + k] != id[k]) return FALSE;
            return r[at + n] == '\r' || r[at + n] == '\n';
        }
    return FALSE;
}

static HGLOBAL answer(const char *text, long *len)
{
    int n = lstrlenA(text);
    char *h = (char *)GlobalAlloc(GMEM_FIXED, n + 1);
    if (!h) { *len = 0; return NULL; }
    lstrcpyA(h, text);
    *len = n;
    return h;
}

EXPORT BOOL __cdecl load(HGLOBAL h, long len) { (void)len; if (h) GlobalFree(h); return TRUE; }
EXPORT BOOL __cdecl loadu(HGLOBAL h, long len) { return load(h, len); }
EXPORT BOOL __cdecl unload(void) { return TRUE; }

EXPORT HGLOBAL __cdecl request(HGLOBAL h, long *len)
{
    const char *r = (const char *)h;
    long n = *len;
    const char *say = "PLUGIN/2.0 204 No Content\r\nCharset: UTF-8\r\n\r\n";
    if (!r) return answer(say, len);
    if (is(r, n, "version")) say = "PLUGIN/2.0 200 OK\r\nCharset: UTF-8\r\nValue: 1.0.0\r\n\r\n";
    else if (is(r, n, "ghostpathlist")) save(L"ssp_ghosts.txt", r, n);
    else if (is(r, n, "balloonpathlist")) save(L"ssp_balloons.txt", r, n);
    else if (is(r, n, "OnInstallComplete")) save(L"ssp_installed.txt", r, n);
    else if (is(r, n, "OnMenuExec"))
    {
        save(L"ssp_from.txt", r, n);            // which ghost it was opened from
        if (!open_window()) say = "PLUGIN/2.0 200 OK\r\nCharset: UTF-8\r\nScript: \\0\\_qGhost Library couldn't open. Is GhostLibrary.exe still in its plugin folder?\\e\r\n\r\n";
    }
    GlobalFree(h);
    return answer(say, len);
}
