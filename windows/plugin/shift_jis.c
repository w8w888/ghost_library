// Stands between SSP and a ghost's own SHIORI (its script engine) when that never says which text format it uses.
// SSP then reads its answers in the language Windows is set to, so on an English PC Japanese comes out as symbols,
// whatever charset is chosen in SSP. This passes everything on unchanged and adds "Charset: Shift_JIS" to answers without one.
// The ghost's SHIORI is named in shift_jis.txt next to this file. If that's missing, it's shiori.dll.
// SSP treats a SHIORI with a getversion function differently, so there are two builds: with -DVERSION for those, and without.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define EXPORT __declspec(dllexport)
typedef BOOL (__cdecl *Load)(HGLOBAL, long);
typedef BOOL (__cdecl *Unload)(void);
typedef HGLOBAL (__cdecl *Request)(HGLOBAL, long *);
typedef HGLOBAL (__cdecl *Version)(long *);

static HINSTANCE self;
static HMODULE inner;
static Load inner_load;
static Unload inner_unload;
static Request inner_request;

BOOL WINAPI DllMain(HINSTANCE h, DWORD why, LPVOID reserved)
{
    (void)reserved;
    if (why == DLL_PROCESS_ATTACH) { self = h; DisableThreadLibraryCalls(h); }
    return TRUE;
}

// The name in shift_jis.txt, in UTF-8. Only a plain file name is taken, never a path.
static void name_of(const wchar_t *list, wchar_t *name, int room)
{
    char b[400];
    DWORD n = 0;
    lstrcpyW(name, L"shiori.dll");
    HANDLE f = CreateFileW(list, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) return;
    BOOL ok = ReadFile(f, b, sizeof b, &n, NULL);
    CloseHandle(f);
    if (!ok) return;
    DWORD end = 0;
    while (end < n && b[end] != '\r' && b[end] != '\n') { if (b[end] == '\\' || b[end] == '/' || b[end] == ':') return; end++; }
    if (end == 0 || end == sizeof b) return;
    wchar_t w[260];
    int m = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, b, (int)end, w, 259);
    if (m <= 0 || m >= room) return;
    w[m] = 0;
    lstrcpyW(name, w);
}

static BOOL ready(void)
{
    wchar_t path[1400], list[1400], name[260];
    if (inner) return TRUE;
    DWORD n = GetModuleFileNameW(self, path, 1000);
    if (n == 0 || n >= 1000) return FALSE;
    while (n > 0 && path[n - 1] != L'\\') n--;
    path[n] = 0;
    lstrcpyW(list, path);
    lstrcatW(list, L"shift_jis.txt");
    name_of(list, name, 260);
    lstrcatW(path, name);
    HMODULE m = LoadLibraryExW(path, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (!m) return FALSE;
    if (m == self) { FreeLibrary(m); return FALSE; }        // named itself
    inner_load = (Load)(void *)GetProcAddress(m, "load");
    inner_unload = (Unload)(void *)GetProcAddress(m, "unload");
    inner_request = (Request)(void *)GetProcAddress(m, "request");
    if (!inner_request) { FreeLibrary(m); return FALSE; }
    inner = m;
    return TRUE;
}

static char low(char c) { return c >= 'A' && c <= 'Z' ? (char)(c + 32) : c; }
// Where to add the line: after the first one. 0 if the answer isn't SHIORI's or already has a charset.
static long gap(const char *r, long n)
{
    static const char start[] = "shiori/", word[] = "charset:";
    long at = 0, i, k;
    if (n < 9) return 0;
    for (k = 0; k < 7; k++) if (low(r[k]) != start[k]) return 0;
    for (i = 0; i + 1 < n && r[i]; i++)
    {
        if (r[i] != '\r' || r[i + 1] != '\n') continue;
        if (!at) at = i + 2;
        if (i + 3 < n && r[i + 2] == '\r' && r[i + 3] == '\n') break;       // the end of the headers
        for (k = 0; k < 8 && i + 2 + k < n && low(r[i + 2 + k]) == word[k]; k++) { }
        if (k == 8) return 0;
    }
    return at;
}

#ifdef VERSION
EXPORT HGLOBAL __cdecl getversion(long *len)
{
    Version own = ready() ? (Version)(void *)GetProcAddress(inner, "getversion") : NULL;
    if (!own) { *len = 0; return NULL; }
    return own(len);
}
#endif

EXPORT BOOL __cdecl load(HGLOBAL h, long len)
{
    if (!ready()) { if (h) GlobalFree(h); return FALSE; }
    if (!inner_load) { if (h) GlobalFree(h); return TRUE; }
    return inner_load(h, len);
}

EXPORT BOOL __cdecl unload(void)
{
    BOOL ok = TRUE;
    if (!inner) return TRUE;
    if (inner_unload) ok = inner_unload();
    FreeLibrary(inner);
    inner = NULL;
    return ok;
}

EXPORT HGLOBAL __cdecl request(HGLOBAL h, long *len)
{
    static const char line[] = "Charset: Shift_JIS\r\n";
    const long more = sizeof line - 1;
    if (!ready()) { if (h) GlobalFree(h); *len = 0; return NULL; }
    HGLOBAL r = inner_request(h, len);
    if (!r || *len <= 0) return r;
    const char *from = (const char *)GlobalLock(r);
    if (!from) return r;
    long n = *len, at = gap(from, n);
    char *to = at ? (char *)GlobalAlloc(GMEM_FIXED, n + more + 1) : NULL;
    if (to)
    {
        CopyMemory(to, from, at);
        CopyMemory(to + at, line, more);
        CopyMemory(to + at + more, from + at, n - at);
        to[n + more] = 0;
    }
    GlobalUnlock(r);
    if (!to) return r;
    GlobalFree(r);
    *len = n + more;
    return to;
}
