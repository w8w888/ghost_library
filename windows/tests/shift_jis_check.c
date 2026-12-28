// Checks shift_jis.dll outside SSP, with old_shiori.dll behind it. Run it in a folder with both, for each build of them.
#include <windows.h>
#include <stdio.h>
#include <string.h>
typedef BOOL (__cdecl *Load)(HGLOBAL, long); typedef BOOL (__cdecl *Unload)(void); typedef HGLOBAL (__cdecl *Request)(HGLOBAL, long *);
static int bad;
static void is(const char *what, int ok) { printf("%s%s\n", ok ? "ok    " : "FAIL  ", what); if (!ok) bad++; }
static HGLOBAL text(const char *s) { char *h = GlobalAlloc(GMEM_FIXED, strlen(s) + 1); strcpy(h, s); return h; }
static char last[5000];
static long ask(Request r, const char *q)
{
    long n = (long)strlen(q); HGLOBAL a = r(text(q), &n);
    last[0] = 0; if (a) { memcpy(last, a, n); last[n] = 0; GlobalFree(a); }
    return a ? n : -1;
}
static void list(const char *s) { FILE *f = fopen("shift_jis.txt", "wb"); fputs(s, f); fclose(f); }
int main(void)
{
    Load load; Unload unload; Request request; HMODULE m;
    list("old_shiori.dll\r\n");
    m = LoadLibraryA(".\\shift_jis.dll"); is("loads", m != NULL); if (!m) return 1;
    load = (Load)(void *)GetProcAddress(m, "load"); unload = (Unload)(void *)GetProcAddress(m, "unload"); request = (Request)(void *)GetProcAddress(m, "request");
    HGLOBAL (__cdecl *version)(long *) = (HGLOBAL (__cdecl *)(long *))(void *)GetProcAddress(m, "getversion");
#ifdef VERSION
    { long n = 0; char *v = version ? version(&n) : NULL; is("passes on getversion before load, as SSP calls it", v && n == 10 && !memcmp(v, "SHIORI/2.5", 10)); if (v) GlobalFree(v); }
#else
    is("has no getversion if the ghost's own hasn't", version == NULL);
#endif
    is("starts the ghost's own", load(text("C:\\x\\"), 5) && GetModuleHandleA("old_shiori.dll") != NULL);
    is("adds the charset and changes nothing else", ask(request, "GET Sentence SHIORI/2.5\r\nEvent: OnBoot\r\n\r\n") == (long)strlen(last)
        && !strcmp(last, "SHIORI/2.5 200 OK\r\nCharset: Shift_JIS\r\nSender: Old\r\nSentence: \\0\\s[0]\x82\xbb\x82\xa4\x82\xc5\x82\xb7\x82\xcb\\e\r\n\r\n"));
    ask(request, "GET Version SHIORI/2.0\r\n\r\n"); is("adds it to the version", strstr(last, "200 OK\r\nCharset: Shift_JIS\r\nID: Old") != NULL);
    ask(request, "NOTIFY x\r\n\r\n"); is("adds it to an empty answer", !strcmp(last, "SHIORI/2.5 204 No Content\r\nCharset: Shift_JIS\r\n\r\n"));
    ask(request, "GET Sentence SHIORI/2.5\r\nEvent: Named\r\n\r\n"); is("leaves a charset that's there", strstr(last, "Shift_JIS") == NULL && strstr(last, "charset: UTF-8") != NULL);
    is("passes on no answer", ask(request, "Nothing\r\n\r\n") == -1);
    for (int i = 0; i < 200000; i++) ask(request, "GET Sentence SHIORI/2.5\r\nEvent: OnBoot\r\n\r\n");
    is("still right after 200,000 more", strstr(last, "Charset: Shift_JIS\r\nSender: Old") != NULL && HeapValidate(GetProcessHeap(), 0, NULL));
    is("stops the ghost's own", unload() && GetModuleHandleA("old_shiori.dll") == NULL);
    list("..\\old_shiori.dll"); is("takes no path", !load(text("C:\\x\\"), 5));
    list("shift_jis.dll"); is("won't start itself", !load(text("C:\\x\\"), 5));
    list("missing.dll"); is("says when it's missing", !load(text("C:\\x\\"), 5) && ask(request, "GET Version SHIORI/2.0\r\n\r\n") == -1);
    FreeLibrary(m);
    printf(bad ? "%d failed\n" : "all good\n", bad);
    return bad;
}
