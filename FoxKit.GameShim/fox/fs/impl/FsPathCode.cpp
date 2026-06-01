#include "FsPathCode.h"
#include "FsDevelopPathResolver.h"
#include <windows.h>
#include <filesystem>
#include <fstream>

namespace fox::fs::impl
{
    // static void Log(const char* msg)
    // {
    //     static std::filesystem::path logPath = []() {
    //         HMODULE hMod = nullptr;
    //         GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS,
    //             reinterpret_cast<LPCWSTR>(&Log), &hMod);
    //         wchar_t buf[MAX_PATH];
    //         GetModuleFileNameW(hMod, buf, MAX_PATH);
    //         return std::filesystem::path(buf).parent_path() / "foxkit_debug.log";
    //     }();
    //     std::ofstream f(logPath, std::ios::app);
    //     if (f) f << "[PathCodeResolver] " << msg << '\n';
    // }

    // ---------------------------------------------------------------------------
    // Instance methods — delegate every call to MainFallbackResolver
    // ---------------------------------------------------------------------------

    bool PathCodeResolver::Bind()
    {
        //Log("Bind");
        return MainFallbackResolver->Bind();
    }

    bool PathCodeResolver::IsSrvListening()
    {
        //Log("IsSrvListening");
        return MainFallbackResolver->IsSrvListening();
    }

    void PathCodeResolver::Close()
    {
        //Log("Close");
        MainFallbackResolver->Close();
    }

    bool PathCodeResolver::Resolve(const char* title, uint64_t code, KernelString* outPath)
    {
        //Log(("Resolve " + std::to_string(code)).c_str());
        return MainFallbackResolver->Resolve(title, code, outPath);
    }

    bool PathCodeResolver::ReserveCode(const char* title, const char* path, uint64_t* outCode)
    {
        //Log(("Resolve " + std::string(path)).c_str());
        return MainFallbackResolver->ReserveCode(title, path, outCode);
    }

    //bool PathCodeResolver::UpdateDevExtensions(const char* title)
    //{
    //    return this->UpdateDevExtensions(title);
    //}

    uint64_t PathCodeResolver::GetCode(const char* title, const char* path)
    {
        return MainFallbackResolver->GetCode(title, path);
    }

    void PathCodeResolver::Release()
    {
        //Log("Release");
        MainFallbackResolver->Release();
    }

    const char* PathCodeResolver::GetDescription()
    {
        //Log("GetDescription");
        return MainFallbackResolver->GetDescription();
    }

    // Trampolines
    static bool __fastcall Trampoline_Bind(PathCodeResolver* self) { return self->PathCodeResolver::Bind(); }
    static bool __fastcall Trampoline_IsSrvListening(PathCodeResolver* self) { return self->PathCodeResolver::IsSrvListening(); }
    static void __fastcall Trampoline_Close(PathCodeResolver* self) { self->PathCodeResolver::Close(); }
    static bool __fastcall Trampoline_Resolve(PathCodeResolver* self, const char* title, uint64_t code, KernelString* outPath) { return self->PathCodeResolver::Resolve(title, code, outPath); }
    static bool __fastcall Trampoline_ReserveCode(PathCodeResolver* self, const char* title, const char* path, uint64_t* outCode) { return self->PathCodeResolver::ReserveCode(title, path, outCode); }
    // static bool __fastcall Trampoline_UpdateDevExtensions(PathCodeResolver* self, const char* title) { return self->PathCodeResolver::UpdateDevExtensions(title); }
    static uint64_t __fastcall Trampoline_GetCode(PathCodeResolver* self, const char* title, const char* path) { return self->PathCodeResolver::GetCode(title, path); }
    static void __fastcall Trampoline_Release(PathCodeResolver* self) { self->PathCodeResolver::Release(); }
    static const char* __fastcall Trampoline_GetDescription(PathCodeResolver* self) { return self->PathCodeResolver::GetDescription(); }

    uint32_t PathCodeResolver::GetVTBLSize() { return sizeof(VTBL); }
    void PathCodeResolver::BindVTBL(void* vtbl)
    {
        VTBL* typedVTBL = static_cast<VTBL*>(vtbl);

        typedVTBL->Bind = &Trampoline_Bind;
        typedVTBL->IsSrvListening = &Trampoline_IsSrvListening;
        typedVTBL->Close = &Trampoline_Close;
        typedVTBL->Resolve = &Trampoline_Resolve;
        typedVTBL->ReserveCode = &Trampoline_ReserveCode;
        // typedVTBL->UpdateDevExtensions = &Trampoline_UpdateDevExtensions;
        typedVTBL->GetCode = &Trampoline_GetCode;
        typedVTBL->Release = &Trampoline_Release;
        typedVTBL->GetDescription = &Trampoline_GetDescription;
    }
} // namespace fox::fs::impl
