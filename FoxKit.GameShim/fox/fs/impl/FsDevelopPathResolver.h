#pragma once

#include "../../FoxKernelString.h"
#include "FsPathCode.h"

namespace fox::fs::impl
{
    class FallbackResolver : IResolver
    {
        uint8_t lock[0x0c];         // 0x08
        uint8_t _pad14[0x04];       // 0x14
        uint8_t sendBuffer[0x18];   // 0x18
        uint8_t tcpSocket[0x08];    // 0x30
        KernelString Name;           // 0x38
                                    // 0x38 
    };

    static_assert(sizeof(FallbackResolver) == 0x58);
}