// A stand-in for an old ghost's SHIORI, for testing shift_jis.dll: it speaks Shift_JIS and never says so.
// Ghost Library looks for the word in an engine to tell, so it's put together here. An Event with "Named" in it gets an answer that does say so, and "Nothing" gets none.
#include <windows.h>
#include <string.h>
#include <stdio.h>
#define EXPORT __declspec(dllexport)
static char folder[1000];
EXPORT BOOL __cdecl load(HGLOBAL h, long len) { if (len > 0 && len < 999) memcpy(folder, h, len); GlobalFree(h); return TRUE; }
EXPORT BOOL __cdecl unload(void) { return TRUE; }
#ifdef VERSION
EXPORT HGLOBAL __cdecl getversion(long *len) { char *r = GlobalAlloc(GMEM_FIXED, 11); memcpy(r, "SHIORI/2.5", 11); *len = 10; return r; }
#endif
EXPORT HGLOBAL __cdecl request(HGLOBAL h, long *len)
{
    char q[4000] = "", a[4000];
    memcpy(q, h, *len < 3999 ? *len : 3999);
    GlobalFree(h);
    if (strstr(q, "Nothing")) { *len = 0; return NULL; }
    if (!strncmp(q, "GET Version", 11)) strcpy(a, "SHIORI/2.5 200 OK\r\nID: Old\r\nCraftman: test\r\nVersion: 1\r\n\r\n");
    else if (!strncmp(q, "GET Sentence", 12) || strstr(q, "Named"))
        // "\0\s[0]" and then "そうですね" (it is), in Shift_JIS
        sprintf(a, "SHIORI/2.5 200 OK\r\n%s%sSender: Old\r\nSentence: \\0\\s[0]\x82\xbb\x82\xa4\x82\xc5\x82\xb7\x82\xcb\\e\r\n\r\n", strstr(q, "Named") ? "char" : "", strstr(q, "Named") ? "set: UTF-8\r\n" : "");
    else strcpy(a, "SHIORI/2.5 204 No Content\r\n\r\n");
    *len = (long)strlen(a);
    char *r = GlobalAlloc(GMEM_FIXED, *len);
    memcpy(r, a, *len);
    return r;
}
