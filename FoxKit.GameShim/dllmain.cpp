#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "fox/fs/impl/FsPathCode.h"
#include <cstdint>

HMODULE g_thisModule;
extern HMODULE origDll; // DInputProxy.cpp

static const uintptr_t Base_Address              = 0x140000000;
static const uintptr_t FileStream_Open_JZ_Address  = 0x140061162;
static const uintptr_t PathCodeResolver_VTBL_Address = 0x1420abc80;

static const uint8_t FileStream_Open_JZ_PatchInstr[6] = { 0x90, 0x90, 0x90, 0x90, 0x90, 0x90 };

bool APIENTRY DllMain(HMODULE hinstDLL, DWORD fdwReason, LPVOID lpvReserved)
{
    if (fdwReason == DLL_PROCESS_ATTACH)
    {
        DisableThreadLibraryCalls(hinstDLL);
        g_thisModule = hinstDLL;

        HMODULE exeModule = GetModuleHandleW(nullptr);
        intptr_t offset = reinterpret_cast<intptr_t>(exeModule) - static_cast<intptr_t>(Base_Address);

        uint8_t* jzAddr = reinterpret_cast<uint8_t*>(FileStream_Open_JZ_Address + offset);
        DWORD oldProtect;
        VirtualProtect(jzAddr, sizeof(FileStream_Open_JZ_PatchInstr), PAGE_EXECUTE_READWRITE, &oldProtect);
        memcpy(jzAddr, FileStream_Open_JZ_PatchInstr, sizeof(FileStream_Open_JZ_PatchInstr));
        VirtualProtect(jzAddr, sizeof(FileStream_Open_JZ_PatchInstr), oldProtect, &oldProtect);

        void* vtbl = reinterpret_cast<void*>(PathCodeResolver_VTBL_Address + offset);
        DWORD vtblSize = fox::fs::impl::PathCodeResolver::GetVTBLSize();
        VirtualProtect(vtbl, vtblSize, PAGE_READWRITE, &oldProtect);
        fox::fs::impl::PathCodeResolver::BindVTBL(vtbl);
        VirtualProtect(vtbl, vtblSize, oldProtect, &oldProtect);

        fox::fs::impl::PathCodeResolver::LoadExplicitDictionary();
    }
    else if (fdwReason == DLL_PROCESS_DETACH)
    {
        FreeLibrary(origDll);
    }

    return true;
}
