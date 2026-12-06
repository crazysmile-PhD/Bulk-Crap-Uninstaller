#include <iostream>
#include <Windows.h>
#include <tchar.h>
#include <cstring> 
#include <string>

std::wstring ExePath()
{
	TCHAR buffer[MAX_PATH] = { 0 };
	GetModuleFileName(NULL, buffer, MAX_PATH);
	std::wstring::size_type pos = std::wstring(buffer).find_last_of(L"\\/");
	return std::wstring(buffer).substr(0, pos);
}

BOOL Is64BitOS()
{
	BOOL bIs64BitOS = FALSE;


	typedef BOOL(WINAPI* LPFN_ISWOW64PROCESS) (HANDLE, PBOOL);

	HMODULE kernel32 = GetModuleHandle(L"kernel32");
	if (kernel32 == NULL)
		return FALSE;

	LPFN_ISWOW64PROCESS fnIsWow64Process = (LPFN_ISWOW64PROCESS)GetProcAddress(kernel32, "IsWow64Process");

	if (NULL != fnIsWow64Process)
	{
		if (!fnIsWow64Process(GetCurrentProcess(), &bIs64BitOS))
		{

			return true;
		}
	}
	return bIs64BitOS;
}

BOOL IsArm64OS()
{
	typedef BOOL(WINAPI* LPFN_ISWOW64PROCESS2) (HANDLE, PUSHORT, PUSHORT);

	HMODULE kernel32 = GetModuleHandle(L"kernel32");
	if (kernel32 == NULL)
		return FALSE;

	LPFN_ISWOW64PROCESS2 fnIsWow64Process2 = (LPFN_ISWOW64PROCESS2)GetProcAddress(kernel32, "IsWow64Process2");
	USHORT processMachine = IMAGE_FILE_MACHINE_UNKNOWN;
	USHORT nativeMachine = IMAGE_FILE_MACHINE_UNKNOWN;

	return NULL != fnIsWow64Process2
		&& fnIsWow64Process2(GetCurrentProcess(), &processMachine, &nativeMachine)
		&& nativeMachine == IMAGE_FILE_MACHINE_ARM64;
}

std::wstring GetLastErrorAsString()
{

	DWORD errorMessageID = ::GetLastError();
	if (errorMessageID == 0) {
		return std::wstring();
	}

	LPWSTR messageBuffer = nullptr;



	size_t size = FormatMessageW(FORMAT_MESSAGE_ALLOCATE_BUFFER | FORMAT_MESSAGE_FROM_SYSTEM | FORMAT_MESSAGE_IGNORE_INSERTS,
		NULL, errorMessageID, MAKELANGID(LANG_NEUTRAL, SUBLANG_DEFAULT), (LPWSTR)&messageBuffer, 0, NULL);


	std::wstring message(messageBuffer, size);


	LocalFree(messageBuffer);

	return message;
}
#include <fstream>
bool fexists(const std::wstring& filename) {
	std::ifstream ifile(filename.c_str());
	return (bool)ifile;
}

bool IsWindowsVersionOrGreater(WORD wMajorVersion, WORD wMinorVersion, WORD wServicePackMajor)
{
    OSVERSIONINFOEXW osvi = { sizeof(osvi), 0, 0, 0, 0, {0}, 0, 0 };
    DWORDLONG        const dwlConditionMask = VerSetConditionMask(
        VerSetConditionMask(
        VerSetConditionMask(
            0, VER_MAJORVERSION, VER_GREATER_EQUAL),
               VER_MINORVERSION, VER_GREATER_EQUAL),
               VER_SERVICEPACKMAJOR, VER_GREATER_EQUAL);

    osvi.dwMajorVersion = wMajorVersion;
    osvi.dwMinorVersion = wMinorVersion;
    osvi.wServicePackMajor = wServicePackMajor;

    return VerifyVersionInfoW(&osvi, VER_MAJORVERSION | VER_MINORVERSION | VER_SERVICEPACKMAJOR, dwlConditionMask) != FALSE;
}

bool isWin7orLater()
{
    return IsWindowsVersionOrGreater(HIBYTE(_WIN32_WINNT_WIN7), LOBYTE(_WIN32_WINNT_WIN7), 1);
}


#pragma comment(lib, "user32.lib")

int main()
{
	std::wstring p;

	if (IsArm64OS())
	{
		p = ExePath() + L"\\win-arm64\\BCUninstaller.exe";
		if (!fexists(p))
		{
			MessageBox(nullptr, L"This installation of BCUninstaller does not have files needed to run on ARM64 versions of Windows.\n\nDownload an ARM64 version of BCUninstaller and try again.", L"Could not start BCUninstaller.", MB_ICONERROR | MB_OK);
			return 1;
		}
	}
	else if (Is64BitOS())
	{
		p = ExePath() + L"\\win-x64\\BCUninstaller.exe";
		if (!fexists(p))
		{
			MessageBox(nullptr, L"This installation of BCUninstaller does not have files needed to run on 64 bit versions of Windows.\n\nDownload a 64 bit version of BCUninstaller and try again. The installer includes both 32 and 64 bit versions.", L"Could not start BCUninstaller.", MB_ICONERROR | MB_OK);
			return 1;
		}
	}
	else
	{
		p = ExePath() + L"\\win-x86\\BCUninstaller.exe";
		if (!fexists(p))
		{
			MessageBox(nullptr, L"This installation of BCUninstaller does not have files needed to run on 32 bit versions of Windows.\n\nDownload a 32 bit version of BCUninstaller and try again. The installer includes both 32 and 64 bit versions.", L"Could not start BCUninstaller.", MB_ICONERROR | MB_OK);
			return 1;
		}
	}

	if(!isWin7orLater())
	{
		MessageBox(nullptr, L"This version of BCUninstaller needs Windows 7 SP1 / Windows Server 2008 R2 SP1 or later. Either update your system, or use an old version of BCUninstaller.\n\nTo bypass this check you can run BCUninstaller.exe directly from one of the subfolders.", L"Could not start BCUninstaller.", MB_ICONERROR | MB_OK);
		return 2;
	}


	p = L"\"" + p + L"\"";

	auto cl = p.c_str();
	size_t pSizeTerminated = p.size() + 1;
	wchar_t* cla = new wchar_t[pSizeTerminated];
	wcscpy_s(cla, pSizeTerminated, cl);

	STARTUPINFO si;
	PROCESS_INFORMATION pi;
	ZeroMemory(&si, sizeof(si));
	si.cb = sizeof(si);
	ZeroMemory(&pi, sizeof(pi));

	if (!CreateProcess(NULL,
		cla,
		NULL,
		NULL,
		FALSE,
		0,
		NULL,
		NULL,
		&si,
		&pi)
		)
	{
		MessageBox(nullptr, (L"Failed to start BCUninstaller - " + GetLastErrorAsString()).c_str(), L"Could not start BCUninstaller.", MB_ICONERROR | MB_OK);
		printf("CreateProcess failed (%lu).\n", GetLastError());
		return 3;
	}





	CloseHandle(pi.hProcess);
	CloseHandle(pi.hThread);
}
