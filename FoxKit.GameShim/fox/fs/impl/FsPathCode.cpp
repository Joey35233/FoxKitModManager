#include "FsPathCode.h"
#include "FsDevelopPathResolver.h"
#include <windows.h>
#include <filesystem>
#include <fstream>
#include <mutex>
#include <string>
#include <unordered_map>

namespace fox::fs::impl
{
    static std::unordered_map<uint64_t, std::string> s_explicitMap;
    static bool s_useExplicitMap = false;

    static void Log(const char* msg)
    {
        static std::ofstream logStream("Debug.log", std::ios::out | std::ios::trunc);

        if (logStream)
            logStream << "[PathCodeResolver] " << msg << std::endl;
    }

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

    bool PathCodeResolver::Resolve(const char* title, uint64_t code, KernelString& outPath)
    {
        if (s_useExplicitMap)
        {
            auto it = s_explicitMap.find(code);
            if (it != s_explicitMap.end())
            {
                KernelString fallbackPath;
                MainFallbackResolver->Resolve(title, code, fallbackPath);
                
                Log(("Resolve: " + it->second + "|" + fallbackPath.CString()).c_str());
                
                outPath.Assign(it->second.c_str()); 
                
                return true;
            }
                
            //Log(("ResolveFail: " + std::to_string(it->first)).c_str());
            
            return false;
        }
        else
        {
            return MainFallbackResolver->Resolve(title, code, outPath);
        }
    }

    bool PathCodeResolver::ReserveCode(const char* title, const char* path, uint64_t& outCode)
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
    static bool __fastcall Trampoline_Resolve(PathCodeResolver* self, const char* title, uint64_t code, KernelString& outPath) { return self->PathCodeResolver::Resolve(title, code, outPath); }
    static bool __fastcall Trampoline_ReserveCode(PathCodeResolver* self, const char* title, const char* path, uint64_t& outCode) { return self->PathCodeResolver::ReserveCode(title, path, outCode); }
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

    void PathCodeResolver::LoadExplicitDictionary()
    {
        std::ifstream file(L"ExplicitPathDictionary.txt");
        if (!file)
        {
            s_useExplicitMap = false;
            Log("ExplicitDictionary: file not found");
            return;
        }

        std::string line;
        while (std::getline(file, line))
        {
            if (!line.empty() && line.back() == '\r')
                line.pop_back();
            // Format: 0x<16 hex digits>\t<path>
            if (line.size() < 20 || line[0] != '0' || line[1] != 'x')
                continue;
            auto tab = line.find('\t', 2);
            if (tab == std::string::npos)
                continue;

            uint64_t code = std::stoull(line.substr(2, tab - 2), nullptr, 16);
            s_explicitMap.emplace(code, line.substr(tab + 1));
        }
        
        s_useExplicitMap = true;

        Log(("ExplicitDictionary: loaded " + std::to_string(s_explicitMap.size()) + " entries").c_str());
    }
} // namespace fox::fs::impl
