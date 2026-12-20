#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#pragma comment(linker, "/export:dme_get_interface=phoenix_drover_media_original.dme_get_interface,@1")

/* The export is forwarded by media-carrier.def; no media ABI is reimplemented. */
BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID reserved) {
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        static WCHAR path[32768];
        DisableThreadLibraryCalls(instance);
        DWORD length = GetModuleFileNameW(instance, path, 32768);
        if (!length || length >= 32768) return FALSE;
        while (length && path[length - 1] != L'\\') --length;
        const WCHAR name[] = L"CoreMessaging.dll";
        if (length + ARRAYSIZE(name) > ARRAYSIZE(path)) return FALSE;
        CopyMemory(path + length, name, sizeof(name));
        if (!LoadLibraryW(path)) return FALSE;
    }
    return TRUE;
}
