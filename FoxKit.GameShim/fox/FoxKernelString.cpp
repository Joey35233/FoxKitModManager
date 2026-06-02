#include "FoxKernelString.h"
#include <windows.h>

namespace fox
{
    KernelString& KernelString::Assign(const char* str)
    {
        static auto fn = []() {
            intptr_t off = reinterpret_cast<intptr_t>(GetModuleHandleW(nullptr)) - 0x140000000LL;
            return reinterpret_cast<KernelString&(__thiscall*)(KernelString*, const char*)>(0x140016b40LL + off);
        }();
        return fn(this, str);
    }
    
    KernelString::KernelString()
    {
        Capacity = 0xf;
        Length = 0;
        InlineData[0] = '\0';
    }
    
    KernelString::KernelString(const char* str) : KernelString()
    {
        Assign(str);
    }
    
    const char* KernelString::CString() const
    {
        if (0xf < this->Capacity)
            return this->Data;
        else
            return this->InlineData;
    }
    
    KernelString::~KernelString()
    {
        static auto fn = []() {
            intptr_t off = reinterpret_cast<intptr_t>(GetModuleHandleW(nullptr)) - 0x140000000LL;
            return reinterpret_cast<void(__thiscall*)(KernelString*)>(0x140002930LL + off);
        }();
        fn(this);
    }
}