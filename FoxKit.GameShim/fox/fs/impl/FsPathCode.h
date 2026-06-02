#pragma once

#include <cstdint>
#include "../../FoxKernelString.h"

namespace fox::fs::impl
{
    class IResolver
    {
    public:
        virtual bool Bind();
        virtual bool IsSrvListening();
        virtual void Close();
        virtual bool Resolve(const char* title, uint64_t code, KernelString& outPath);
        virtual bool ReserveCode(const char* title, const char* path, uint64_t& outCode);
        virtual bool UpdateDevExtensions(const char* title);
        virtual uint64_t GetCode(const char* title, const char* path);
        virtual void Release();
        virtual const char* GetDescription();
    };

    class PathCodeResolver : IResolver
    {
    public:
        uint8_t Thread[0x80];

        uint8_t _pad88[0x08];

        const char* AssetTitle;

        uint8_t _pad98[0x40];

        IResolver* MainFallbackResolver;
        IResolver* SecondaryFallbackResolver;

        uint8_t _pade8[0x10];

        uint8_t SyncEvents[0x208];

        uint64_t TickA;
        uint64_t TickB;

        uint8_t _pad310[0x10];

        virtual bool Bind() override;
        virtual bool IsSrvListening() override;
        virtual void Close() override;
        virtual bool Resolve(const char* title, uint64_t code, KernelString& outPath) override;
        virtual bool ReserveCode(const char* title, const char* path, uint64_t& outCode) override;
        virtual bool UpdateDevExtensions(const char* title) override;
        virtual uint64_t GetCode(const char* title, const char* path) override;
        virtual void Release() override;
        virtual const char* GetDescription() override;

        static uint32_t GetVTBLSize();
        static void BindVTBL(void* vtbl);

        static void LoadExplicitDictionary();

    private:
        struct VTBL
        {
            bool(__fastcall* Bind)(PathCodeResolver*);
            bool(__fastcall* IsSrvListening)(PathCodeResolver*);
            void(__fastcall* Close)(PathCodeResolver*);
            bool(__fastcall* Resolve)(PathCodeResolver*, const char*, uint64_t, KernelString&);
            bool(__fastcall* ReserveCode)(PathCodeResolver*, const char*, const char*, uint64_t&);
            bool(__fastcall* UpdateDevExtensions)(PathCodeResolver*, const char*);
            uint64_t(__fastcall* GetCode)(PathCodeResolver*, const char*, const char*);
            void(__fastcall* Release)(PathCodeResolver*);
            const char* (__fastcall* GetDescription)(PathCodeResolver*);
        };
    };

    static_assert(sizeof(PathCodeResolver) == 0x320);
}
