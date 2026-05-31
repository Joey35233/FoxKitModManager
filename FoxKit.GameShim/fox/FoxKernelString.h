#pragma once

#include <cstdint>
#include <cstddef>

namespace fox
{
	class KernelString
	{
		union
		{
			char* Data;
			char InlineData[16];
		};

		size_t Length;
		size_t Capacity;
	};

	class KernelWideString
	{
		union
		{
			wchar_t* Data;
			wchar_t InlineData[8];
		};

		size_t Length;
		size_t Capacity;
	};
}