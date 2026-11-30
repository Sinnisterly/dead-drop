#include "loader.h"

#include <stdio.h>
#include <string.h>

typedef void MonoDomain;
typedef void MonoAssembly;
typedef void MonoImage;
typedef void MonoClass;
typedef void MonoMethod;
typedef void MonoObject;
typedef void MonoString;

typedef MonoDomain* (*get_root_domain_fn)(void);
typedef void* (*thread_attach_fn)(MonoDomain*);
typedef MonoImage* (*image_loaded_fn)(const char*);
typedef MonoImage* (*image_open_from_data_fn)(char*, UINT32, int, int*);
typedef MonoAssembly* (*assembly_load_from_full_fn)(MonoImage*, const char*, int*, int);
typedef MonoImage* (*assembly_get_image_fn)(MonoAssembly*);
typedef MonoClass* (*class_from_name_fn)(MonoImage*, const char*, const char*);
typedef MonoMethod* (*class_get_method_fn)(MonoClass*, const char*, int);
typedef MonoObject* (*runtime_invoke_fn)(MonoMethod*, void*, void**, MonoObject**);
typedef MonoString* (*object_to_string_fn)(MonoObject*, MonoObject**);
typedef char* (*string_to_utf8_fn)(MonoString*);
typedef void (*mono_free_fn)(void*);

#define PAYLOAD_ID 101
#define PAYLOAD_NAME "DeadDrop"
#define ENTRY_NAMESPACE "DeadDrop"
#define ENTRY_CLASS "Boot"
#define ENTRY_METHOD "Start"

static char g_log[MAX_PATH];
static volatile LONG g_started;

void Loader_Log(const char* message)
{
    FILE* f = NULL;
    if (!message || !g_log[0] || fopen_s(&f, g_log, "a") != 0 || !f) return;
    SYSTEMTIME st;
    GetLocalTime(&st);
    fprintf(f, "%02u:%02u:%02u.%03u [loader] %s\n", st.wHour, st.wMinute, st.wSecond, st.wMilliseconds, message);
    fclose(f);
}

static void Logf(const char* fmt, const char* a, int b)
{
    char line[512];
    snprintf(line, sizeof(line), fmt, a, b);
    Loader_Log(line);
}

// Log goes next to the game. The previous run is kept as DeadDrop.prev.log.
static void OpenLog(HMODULE self)
{
    char dir[MAX_PATH];
    DWORD n = GetModuleFileNameA(self, dir, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) return;
    char* slash = strrchr(dir, '\\');
    if (!slash) return;
    slash[1] = 0;

    char prev[MAX_PATH];
    snprintf(g_log, MAX_PATH, "%sDeadDrop.log", dir);
    snprintf(prev, MAX_PATH, "%sDeadDrop.prev.log", dir);
    MoveFileExA(g_log, prev, MOVEFILE_REPLACE_EXISTING);
}

static MonoAssembly* LoadPayload(HMODULE self, image_open_from_data_fn open, assembly_load_from_full_fn load)
{
    HRSRC res = FindResourceW(self, MAKEINTRESOURCEW(PAYLOAD_ID), MAKEINTRESOURCEW(10));
    HGLOBAL h = res ? LoadResource(self, res) : NULL;
    void* data = h ? LockResource(h) : NULL;
    DWORD size = res ? SizeofResource(self, res) : 0;
    if (!data || size == 0)
    {
        Loader_Log("payload resource missing");
        return NULL;
    }

    int status = 0;
    MonoImage* image = open((char*)data, size, 1, &status);
    if (!image || status != 0)
    {
        Logf("opening payload image failed (%s status %d)", PAYLOAD_NAME, status);
        return NULL;
    }
    status = 0;
    MonoAssembly* assembly = load(image, PAYLOAD_NAME, &status, 0);
    if (!assembly || status != 0)
    {
        Logf("loading payload assembly failed (%s status %d)", PAYLOAD_NAME, status);
        return NULL;
    }
    Logf("payload loaded (%s, %d bytes)", PAYLOAD_NAME, (int)size);
    return assembly;
}

static void LogException(MonoObject* exc, object_to_string_fn to_string, string_to_utf8_fn to_utf8, mono_free_fn mfree)
{
    MonoObject* inner = NULL;
    MonoString* s = (to_string && to_utf8) ? to_string(exc, &inner) : NULL;
    char* text = s ? to_utf8(s) : NULL;
    if (!text)
    {
        Loader_Log("entry point threw an exception");
        return;
    }
    char line[2048];
    snprintf(line, sizeof(line), "entry point threw: %s", text);
    Loader_Log(line);
    if (mfree) mfree(text);
}

// Wait until Unity's engine assemblies are loaded. Attaching earlier can crash.
static MonoDomain* WaitForRuntime(get_root_domain_fn root, image_loaded_fn loaded)
{
    MonoDomain* domain = NULL;
    for (int i = 0; i < 1200 && !domain; i++)
    {
        domain = root();
        if (!domain) Sleep(100);
    }
    if (!domain)
    {
        Loader_Log("Mono root domain never appeared");
        return NULL;
    }
    for (int i = 0; i < 1200; i++)
    {
        if (loaded("UnityEngine.CoreModule") && loaded("TeamSoda.Duckov.Core"))
        {
            Sleep(500);
            return domain;
        }
        Sleep(100);
    }
    Loader_Log("game assemblies not seen after 120 s, trying anyway");
    return domain;
}

#define GET(type, name) type name = (type)GetProcAddress(mono, "mono_" #name)

static DWORD WINAPI Worker(LPVOID param)
{
    HMODULE self = (HMODULE)param;
    DWORD began = GetTickCount();
    Loader_Log("waiting for Mono");

    HMODULE mono = NULL;
    for (int i = 0; i < 1200 && !mono; i++)
    {
        mono = GetModuleHandleW(L"mono-2.0-bdwgc.dll");
        if (!mono) Sleep(100);
    }
    if (!mono)
    {
        Loader_Log("mono-2.0-bdwgc.dll never loaded, stopping");
        return 1;
    }

    GET(get_root_domain_fn, get_root_domain);
    GET(thread_attach_fn, thread_attach);
    GET(image_loaded_fn, image_loaded);
    GET(image_open_from_data_fn, image_open_from_data);
    GET(assembly_load_from_full_fn, assembly_load_from_full);
    GET(assembly_get_image_fn, assembly_get_image);
    GET(class_from_name_fn, class_from_name);
    GET(class_get_method_fn, class_get_method_from_name);
    GET(runtime_invoke_fn, runtime_invoke);
    GET(object_to_string_fn, object_to_string);
    GET(string_to_utf8_fn, string_to_utf8);
    GET(mono_free_fn, free);

    if (!get_root_domain || !thread_attach || !image_loaded || !image_open_from_data || !assembly_load_from_full ||
        !assembly_get_image || !class_from_name || !class_get_method_from_name || !runtime_invoke)
    {
        Loader_Log("a required Mono export is missing, stopping");
        return 2;
    }

    MonoDomain* domain = WaitForRuntime(get_root_domain, image_loaded);
    if (!domain) return 3;

    __try { thread_attach(domain); }
    __except (EXCEPTION_EXECUTE_HANDLER)
    {
        Loader_Log("attaching to Mono crashed, stopping");
        return 4;
    }
    Logf("attached to Mono after %s%d ms", "", (int)(GetTickCount() - began));

    MonoAssembly* assembly = LoadPayload(self, image_open_from_data, assembly_load_from_full);
    if (!assembly) return 5;

    MonoClass* klass = class_from_name(assembly_get_image(assembly), ENTRY_NAMESPACE, ENTRY_CLASS);
    MonoMethod* start = klass ? class_get_method_from_name(klass, ENTRY_METHOD, 0) : NULL;
    if (!start)
    {
        Loader_Log("entry point DeadDrop.Boot.Start not found");
        return 6;
    }

    MonoObject* exc = NULL;
    __try { runtime_invoke(start, NULL, NULL, &exc); }
    __except (EXCEPTION_EXECUTE_HANDLER)
    {
        Loader_Log("entry point crashed");
        return 7;
    }
    if (exc)
    {
        LogException(exc, object_to_string, string_to_utf8, free);
        return 8;
    }
    Loader_Log("entry point returned");
    return 0;
}

void Loader_Start(HMODULE self)
{
    if (InterlockedCompareExchange(&g_started, 1, 0) != 0) return;

    // A second copy of the DLL in the same process must not boot twice.
    HANDLE once = CreateMutexW(NULL, FALSE, L"Local\\DeadDrop.Loader");
    if (once && GetLastError() == ERROR_ALREADY_EXISTS) return;

    OpenLog(self);
    HANDLE t = CreateThread(NULL, 0, Worker, self, 0, NULL);
    if (t) CloseHandle(t);
    else Loader_Log("could not start the loader thread");
}
