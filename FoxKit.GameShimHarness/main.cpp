#include <windows.h>
#include <filesystem>
#include <iostream>
#include <tlhelp32.h>

namespace fs = std::filesystem;

static bool InjectDll(HANDLE hProcess, const fs::path& dllPath);

static HANDLE OpenExplorerProcess()
{
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (snap == INVALID_HANDLE_VALUE)
        return nullptr;

    PROCESSENTRY32W pe = { .dwSize = sizeof(pe) };
    HANDLE result = nullptr;
    for (BOOL ok = Process32FirstW(snap, &pe); ok; ok = Process32NextW(snap, &pe))
    {
        if (_wcsicmp(pe.szExeFile, L"explorer.exe") == 0)
        {
            result = OpenProcess(PROCESS_CREATE_PROCESS, FALSE, pe.th32ProcessID);
            break;
        }
    }
    CloseHandle(snap);
    return result;
}

int wmain(int argc, wchar_t* argv[])
{
    if (argc < 2)
        return 0;

    fs::path exePath = argv[1];
    if (exePath.filename() != L"mgsvtpp.exe" || !fs::exists(exePath))
        return 0;

    fs::path shimPath = fs::path(argv[0]).parent_path() / L"FoxKit.GameShim.dll";
    if (!fs::exists(shimPath))
    {
        std::wcerr << L"Not found: " << shimPath.native() << L'\n';
        return 1;
    }

    HANDLE hExplorer = OpenExplorerProcess();
    if (!hExplorer)
    {
        std::wcerr << L"Could not open explorer.exe: " << GetLastError() << L'\n';
        return 1;
    }

    SIZE_T attrListSize = 0;
    InitializeProcThreadAttributeList(nullptr, 1, 0, &attrListSize);
    auto attrList = static_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(malloc(attrListSize));
    InitializeProcThreadAttributeList(attrList, 1, 0, &attrListSize);
    UpdateProcThreadAttribute(attrList, 0, PROC_THREAD_ATTRIBUTE_PARENT_PROCESS,
                              &hExplorer, sizeof(hExplorer), nullptr, nullptr);

    std::wcout << L"Launching (suspended, parent=explorer): " << exePath.native() << L'\n';

    STARTUPINFOEXW si = {};
    si.StartupInfo.cb = sizeof(STARTUPINFOEXW);
    si.lpAttributeList = attrList;
    PROCESS_INFORMATION pi = {};

    if (!CreateProcessW(exePath.c_str(), nullptr, nullptr, nullptr, FALSE,
                        CREATE_SUSPENDED | EXTENDED_STARTUPINFO_PRESENT,
                        nullptr, nullptr, &si.StartupInfo, &pi))
    {
        std::wcerr << L"CreateProcess failed: " << GetLastError() << L'\n';
        DeleteProcThreadAttributeList(attrList);
        free(attrList);
        CloseHandle(hExplorer);
        return 1;
    }

    std::wcout << L"PID=" << pi.dwProcessId << L'\n';

    if (!InjectDll(pi.hProcess, shimPath))
    {
        TerminateProcess(pi.hProcess, 1);
        std::wcerr << L"Injection failed; process terminated.\n";
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        DeleteProcThreadAttributeList(attrList);
        free(attrList);
        CloseHandle(hExplorer);
        return 1;
    }

    ResumeThread(pi.hThread);
    std::wcout << L"Process resumed.\n";

    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);
    DeleteProcThreadAttributeList(attrList);
    free(attrList);
    CloseHandle(hExplorer);
    return 0;
}

static bool InjectDll(HANDLE processHandle, const fs::path& dllPath)
{
    std::wstring pathStr = dllPath.native();
    size_t pathBytes = (pathStr.size() + 1) * sizeof(wchar_t);

    void* pathMem = VirtualAllocEx(processHandle, nullptr, pathBytes, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (!pathMem)
    {
        std::wcerr << L"VirtualAllocEx failed: " << GetLastError() << L'\n';
        return false;
    }

    bool ok = false;
    if (WriteProcessMemory(processHandle, pathMem, pathStr.data(), pathBytes, nullptr))
    {
        HMODULE kernelModule = GetModuleHandleW(L"kernel32.dll");
        LPTHREAD_START_ROUTINE loadLibW = reinterpret_cast<LPTHREAD_START_ROUTINE>(GetProcAddress(kernelModule, "LoadLibraryW"));

        HANDLE shimThreadHandle = CreateRemoteThread(processHandle, nullptr, 0, loadLibW, pathMem, 0, nullptr);
        if (shimThreadHandle)
        {
            WaitForSingleObject(shimThreadHandle, INFINITE);
            CloseHandle(shimThreadHandle);
            ok = true;
        }
        else
        {
            std::wcerr << L"CreateRemoteThread failed: " << GetLastError() << L'\n';
        }
    }

    VirtualFreeEx(processHandle, pathMem, 0, MEM_RELEASE);
    return ok;
}
