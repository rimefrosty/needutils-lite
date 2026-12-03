// NeedCmd.cpp  --  chat commands for the NEEDRO client (NeedCmd.asi)
//
// Reverse-engineered from the shipped NeedCmd.asi (the original source was lost) and
// checked against it: the command handler and the message filter were run side by side
// in an emulator and give identical results for the same inputs.
//
// What it does
//   * Hooks the client's chat-line parser (NEEDClient.exe + 0x944EE0, signature-checked).
//     Only lines that come from the chat box (return address NEEDClient.exe + 0x4F9063)
//     and start with '/' are looked at. Everything else goes straight to the original.
//   * Handles /range and /overlay and writes the values into NeedMapOverlay.ini
//     (section [MapOverlay]); NeedMapOverlay.asi re-reads that file, so changes apply live.
//     Results are written to NeedCmd.log (next to the .asi, trimmed at 32 KB).
//   * After a handled command, the next message 0x2a seen by the UI object is dropped for
//     400 ms. That message is what would otherwise open/submit the chat line again.
//   * Message filter: slot 6 of the UI object's vtable (global at NEEDClient.exe + 0xDEDEBC)
//     is replaced by MsgDetour, which forwards to the saved original (up to 16 vtables).
//
// Commands (case-insensitive, short forms in brackets)
//   /range N                 radius in cells, 1..32          [/rg N]
//   /overlay                 log the current values          [/ol]
//   /overlay on | off        show / hide the circle
//   /overlay alpha N         opacity 0..255                  [a]
//   /overlay thick N         line thickness 1..12            [t]  (also: thickness)
//   /overlay color RRGGBB    circle colour, '#' optional     [c]  (also: colour)
//   /overlay mode circle|cells                               [m]
//
// Build (32-bit, same toolchain as the other NEED plugins): see build.bat
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdarg.h>

// RVAs inside NEEDClient.exe
static const DWORD RVA_PARSER   = 0x944EE0;   // chat-line parser function (SEH prologue, signature-checked)
static const DWORD RVA_PARSER_CALLSITE = 0x4F9063; // only handle calls coming from this return address
static const DWORD RVA_UIOBJ    = 0xDEDEBC;   // global pointer to the UI object whose vtable we hook

struct Hook { void* vtbl; void* orig; };

static int   g_n;                 // number of hooked vtables
static Hook  g_h[16];             // vtable -> original slot-6 function
static void* g_origParser;        // trampoline to the original parser
static DWORD g_dropUntil;         // tick until which message 0x2a is swallowed
static HMODULE g_base;            // NEEDClient.exe base
static char  g_log[260];
static char  g_ini[260];

static int __fastcall MsgDetour(void* self, void* edx, int msg, int a, int b, int c, int d)
{
    (void)edx;
    typedef int (__thiscall *Fn)(void*, int, int, int, int, int);
    if (msg == 0x2a && g_dropUntil) {
        DWORD now = GetTickCount();
        DWORD t = g_dropUntil;
        g_dropUntil = 0;
        if ((int)(now - t) < 0) return 0;
    }
    void* vtbl = *(void**)self;
    for (int i = 0; i < g_n; i++) {
        if (g_h[i].vtbl == vtbl) {
            if (!g_h[i].orig) return 0;
            return ((Fn)g_h[i].orig)(self, msg, a, b, c, d);
        }
    }
    return 0;
}

static bool Readable(const void* p, size_t n)
{
    const BYTE* a = (const BYTE*)p;
    while (n) {
        MEMORY_BASIC_INFORMATION mbi;
        if (!VirtualQuery(a, &mbi, sizeof mbi)) return false;
        if (mbi.State != MEM_COMMIT || (mbi.Protect & (PAGE_NOACCESS | PAGE_GUARD))) return false;
        size_t avail = (const BYTE*)mbi.BaseAddress + mbi.RegionSize - a;
        size_t take = avail > n ? n : avail;
        a += take;
        n -= take;
    }
    return true;
}

static void Log(const char* fmt, ...)
{
    WIN32_FILE_ATTRIBUTE_DATA fad;
    if (GetFileAttributesExA(g_log, GetFileExInfoStandard, &fad) && fad.nFileSizeLow > 0x8000)
        DeleteFileA(g_log);
    FILE* f = fopen(g_log, "a");
    if (!f) return;
    SYSTEMTIME st;
    GetLocalTime(&st);
    fprintf(f, "[%02d:%02d:%02d] ", st.wHour, st.wMinute, st.wSecond);
    va_list ap;
    va_start(ap, fmt);
    vfprintf(f, fmt, ap);
    va_end(ap);
    fputc('\n', f);
    fclose(f);
}

static void WriteIni(const char* key, const char* val)
{
    WritePrivateProfileStringA("MapOverlay", key, val, g_ini);
}

static int __fastcall ParserDetour(void* self, void* edx, const char* text, int* out, void* extra);

static DWORD WINAPI Poll(LPVOID)
{
    g_base = GetModuleHandleA(NULL);
    Log("NeedCmd starting");
    Sleep(1500);

    BYTE* p = (BYTE*)g_base + RVA_PARSER;
    if (!Readable(p, 10) ||
        *(DWORD*)p != 0x6aec8b55 || *(DWORD*)(p + 4) != 0x68b168ff || *(WORD*)(p + 8) != 0xf1) {
        Log("parser: signature mismatch, commands disabled");
        return 0;
    }
    BYTE* tramp = (BYTE*)VirtualAlloc(NULL, 0x20, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    if (!tramp) return 0;
    *(DWORD*)tramp = *(DWORD*)p;
    tramp[4] = p[4];
    tramp[5] = 0xE9;
    *(int*)(tramp + 6) = (int)((p + 5) - (tramp + 10));

    DWORD old;
    if (!VirtualProtect(p, 5, PAGE_EXECUTE_READWRITE, &old)) return 0;
    g_origParser = tramp;                      // must be valid before the jump goes live
    p[0] = 0xE9;
    *(int*)(p + 1) = (int)((BYTE*)ParserDetour - (p + 5));
    VirtualProtect(p, 5, old, &old);
    FlushInstructionCache(GetCurrentProcess(), p, 5);
    Log("parser hooked");

    for (;;) {
        Sleep(250);
        BYTE* base = (BYTE*)g_base;
        void** pobj = (void**)(base + RVA_UIOBJ);
        if (!Readable(pobj, 4)) continue;
        void** obj = (void**)*pobj;
        if (!obj) continue;
        if (!Readable(obj, 4)) continue;
        void** vtbl = (void**)*obj;
        if (!vtbl) continue;
        void** slot = vtbl + 6;
        if (!Readable(slot, 4)) continue;

        bool hooked = false;
        for (int i = 0; i < g_n; i++)
            if (g_h[i].vtbl == vtbl) { hooked = g_h[i].orig != NULL; break; }
        if (g_n > 15 || hooked) continue;

        void* orig = *slot;
        if ((DWORD)orig - 0x400000 > 0x7fbfffff) continue;
        DWORD o2;
        if (!VirtualProtect(slot, 4, PAGE_READWRITE, &o2)) continue;
        g_h[g_n].vtbl = vtbl;                  // record first, then swap the slot
        g_h[g_n].orig = orig;
        g_n++;
        *slot = (void*)MsgDetour;
        VirtualProtect(slot, 4, o2, &o2);
        Log("hooked vtable %08X", (unsigned)(size_t)vtbl);
    }
}

// Handles one chat line. Returns true when it was one of our commands (and has been executed).
static inline __attribute__((always_inline)) bool Handle(const char* text, int* out)
{
    if (!Readable(text, 2) || text[0] != '/') return false;
    if (!Readable(text, strnlen(text, 200) + 1)) return false;

    char line[96];
    size_t i = 0;
    unsigned char c = (unsigned char)text[0];
    if (c) {
        for (;;) {
            if (i == 95) return false;
            line[i] = (c >= 'A' && c <= 'Z') ? (char)(c + 32) : (char)c;
            i++;
            c = (unsigned char)text[i];
            if (!c) break;
        }
    }
    line[i] = 0;

    char cmd[16] = {0}, arg1[24] = {0}, arg2[24] = {0};
    int n = sscanf(line, "%15s %23s %23s", cmd, arg1, arg2);
    if (n <= 0) return false;

    // Short forms. Everything below only ever sees the full names.
    if (strcmp(cmd, "/ol") == 0) strcpy(cmd, "/overlay");
    else if (strcmp(cmd, "/rg") == 0) strcpy(cmd, "/range");
    if (strcmp(cmd, "/overlay") == 0) {
        if (strcmp(arg1, "a") == 0) strcpy(arg1, "alpha");
        else if (strcmp(arg1, "t") == 0) strcpy(arg1, "thick");
        else if (strcmp(arg1, "c") == 0) strcpy(arg1, "color");
        else if (strcmp(arg1, "m") == 0) strcpy(arg1, "mode");
    }

    char buf[16];

    if (strcmp(cmd, "/range") == 0) {
        if (n == 1) {
            Log("/range: current=%d", GetPrivateProfileIntA("MapOverlay", "range", 9, g_ini));
        } else {
            int v = atoi(arg1);
            if (v > 32) v = 32;
            if (v <= 0) v = 1;
            sprintf(buf, "%d", v);
            WriteIni("range", buf);
            Log("/range %d", v);
        }
    } else if (strcmp(cmd, "/overlay") == 0) {
        if (n == 1) {
            int thick = GetPrivateProfileIntA("MapOverlay", "thickness", 4, g_ini);
            int alpha = GetPrivateProfileIntA("MapOverlay", "alpha", 110, g_ini);
            int range = GetPrivateProfileIntA("MapOverlay", "range", 9, g_ini);
            int cast  = GetPrivateProfileIntA("MapOverlay", "castrange", 1, g_ini);
            Log("/overlay: castrange=%d range=%d alpha=%d thick=%d", cast, range, alpha, thick);
        } else if (strcmp(arg1, "on") == 0) {
            sprintf(buf, "%d", 1);
            WriteIni("castrange", buf);
            Log("/overlay on");
        } else if (strcmp(arg1, "off") == 0) {
            sprintf(buf, "%d", 0);
            WriteIni("castrange", buf);
            Log("/overlay off");
        } else if (strcmp(arg1, "alpha") == 0 && n != 2) {
            int v = atoi(arg2);
            if (v > 255) v = 255;
            if (v < 0) v = 0;
            sprintf(buf, "%d", v);
            WriteIni("alpha", buf);
            Log("/overlay alpha %s", arg2);
        } else if ((strcmp(arg1, "thick") == 0 || strcmp(arg1, "thickness") == 0) && n != 2) {
            int v = atoi(arg2);
            if (v > 12) v = 12;
            if (v <= 0) v = 1;
            sprintf(buf, "%d", v);
            WriteIni("thickness", buf);
            Log("/overlay thick %s", arg2);
        } else if ((strcmp(arg1, "color") == 0 || strcmp(arg1, "colour") == 0) && n != 2) {
            char* end = NULL;
            const char* s = arg2[0] == '#' ? arg2 + 1 : arg2;
            unsigned long v = strtoul(s, &end, 16);
            if (end && *end == 0 && strlen(arg2) <= 7) {
                sprintf(buf, "%06lX", v & 0xFFFFFF);
                WriteIni("castrange_color", buf);
                Log("/overlay color %s", buf);
            } else {
                Log("/overlay color: bad value '%s'", arg2);
            }
        } else if (strcmp(arg1, "mode") == 0 && n != 2) {
            sprintf(buf, "%d", strcmp(arg2, "cells") != 0);
            WriteIni("mode", buf);
            Log("/overlay mode %s", arg2);
        } else {
            Log("/overlay: unknown option '%s'", arg1);
        }
    } else {
        return false;
    }

    if (out && Readable(out, 4)) *out = 3;
    g_dropUntil = GetTickCount() + 400;
    return true;
}

static int __fastcall ParserDetour(void* self, void* edx, const char* text, int* out, void* extra)
{
    typedef int (__fastcall *Fn)(void*, void*, const char*, int*, void*);
    if (text && (DWORD)__builtin_return_address(0) == (DWORD)g_base + RVA_PARSER_CALLSITE && Handle(text, out))
        return -1;
    return ((Fn)g_origParser)(self, edx, text, out, extra);
}

BOOL WINAPI DllMain(HINSTANCE h, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH) {
        char dir[260];
        GetModuleFileNameA(h, dir, 260);
        char* s = strrchr(dir, '\\');
        if (s) *s = 0;
        sprintf(g_ini, "%s\\NeedMapOverlay.ini", dir);
        sprintf(g_log, "%s\\NeedCmd.log", dir);
        DisableThreadLibraryCalls(h);
        CreateThread(NULL, 0, Poll, NULL, 0, NULL);
    }
    return TRUE;
}
