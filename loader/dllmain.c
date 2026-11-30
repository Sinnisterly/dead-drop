#include "loader.h"

#include <wchar.h>

static HMODULE g_real;

// Each export forwards to System32\version.dll.
#define FORWARD(ret, name, args, callargs) \
    typedef ret (WINAPI *name##_fn) args; \
    static name##_fn p_##name; \
    ret WINAPI name args { \
        if (!p_##name) { SetLastError(ERROR_PROC_NOT_FOUND); return (ret)0; } \
        return p_##name callargs; \
    }

FORWARD(BOOL, GetFileVersionInfoA, (LPCSTR a, DWORD b, DWORD c, LPVOID d), (a, b, c, d))
FORWARD(BOOL, GetFileVersionInfoByHandle, (DWORD a, HANDLE b, LPVOID c, DWORD d), (a, b, c, d))
FORWARD(BOOL, GetFileVersionInfoExA, (DWORD a, LPCSTR b, DWORD c, DWORD d, LPVOID e), (a, b, c, d, e))
FORWARD(BOOL, GetFileVersionInfoExW, (DWORD a, LPCWSTR b, DWORD c, DWORD d, LPVOID e), (a, b, c, d, e))
FORWARD(DWORD, GetFileVersionInfoSizeA, (LPCSTR a, LPDWORD b), (a, b))
FORWARD(DWORD, GetFileVersionInfoSizeExA, (DWORD a, LPCSTR b, LPDWORD c), (a, b, c))
FORWARD(DWORD, GetFileVersionInfoSizeExW, (DWORD a, LPCWSTR b, LPDWORD c), (a, b, c))
FORWARD(DWORD, GetFileVersionInfoSizeW, (LPCWSTR a, LPDWORD b), (a, b))
FORWARD(BOOL, GetFileVersionInfoW, (LPCWSTR a, DWORD b, DWORD c, LPVOID d), (a, b, c, d))
FORWARD(DWORD, VerFindFileA, (DWORD a, LPCSTR b, LPCSTR c, LPCSTR d, LPSTR e, PUINT f, LPSTR g, PUINT h), (a, b, c, d, e, f, g, h))
FORWARD(DWORD, VerFindFileW, (DWORD a, LPCWSTR b, LPCWSTR c, LPCWSTR d, LPWSTR e, PUINT f, LPWSTR g, PUINT h), (a, b, c, d, e, f, g, h))
FORWARD(DWORD, VerInstallFileA, (DWORD a, LPCSTR b, LPCSTR c, LPCSTR d, LPCSTR e, LPCSTR f, LPSTR g, PUINT h), (a, b, c, d, e, f, g, h))
FORWARD(DWORD, VerInstallFileW, (DWORD a, LPCWSTR b, LPCWSTR c, LPCWSTR d, LPCWSTR e, LPCWSTR f, LPWSTR g, PUINT h), (a, b, c, d, e, f, g, h))
FORWARD(DWORD, VerLanguageNameA, (DWORD a, LPSTR b, DWORD c), (a, b, c))
FORWARD(DWORD, VerLanguageNameW, (DWORD a, LPWSTR b, DWORD c), (a, b, c))
FORWARD(BOOL, VerQueryValueA, (LPCVOID a, LPCSTR b, LPVOID* c, PUINT d), (a, b, c, d))
FORWARD(BOOL, VerQueryValueW, (LPCVOID a, LPCWSTR b, LPVOID* c, PUINT d), (a, b, c, d))

static void BindReal(void)
{
    wchar_t path[MAX_PATH];
    UINT n = GetSystemDirectoryW(path, MAX_PATH);
    if (n == 0 || n + 13 >= MAX_PATH) return;
    wcscat_s(path, MAX_PATH, L"\\version.dll");
    g_real = LoadLibraryW(path);
    if (!g_real) return;

#define BIND(name) p_##name = (name##_fn)GetProcAddress(g_real, #name)
    BIND(GetFileVersionInfoA);
    BIND(GetFileVersionInfoByHandle);
    BIND(GetFileVersionInfoExA);
    BIND(GetFileVersionInfoExW);
    BIND(GetFileVersionInfoSizeA);
    BIND(GetFileVersionInfoSizeExA);
    BIND(GetFileVersionInfoSizeExW);
    BIND(GetFileVersionInfoSizeW);
    BIND(GetFileVersionInfoW);
    BIND(VerFindFileA);
    BIND(VerFindFileW);
    BIND(VerInstallFileA);
    BIND(VerInstallFileW);
    BIND(VerLanguageNameA);
    BIND(VerLanguageNameW);
    BIND(VerQueryValueA);
    BIND(VerQueryValueW);
#undef BIND
}

// Only boot inside the game, not the crash handler or other tools in the folder.
static BOOL IsGameProcess(void)
{
    wchar_t exe[MAX_PATH];
    DWORD n = GetModuleFileNameW(NULL, exe, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) return FALSE;
    const wchar_t* name = wcsrchr(exe, L'\\');
    name = name ? name + 1 : exe;
    return _wcsicmp(name, L"Duckov.exe") == 0;
}

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID reserved)
{
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH)
    {
        DisableThreadLibraryCalls(module);
        BindReal();
        if (IsGameProcess()) Loader_Start(module);
    }
    return TRUE;
}
