// Pywel Reward Guard. Ultimate ASI Loader invokes InitializeASI outside DllMain.
// Read only the two known files in marked slots. Never open a live save for writing.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <bcrypt.h>
#include <array>
#include <filesystem>
#include <fstream>
#include <string>
#include <vector>
#include <cwchar>
#pragma comment(lib,"bcrypt.lib")

namespace fs = std::filesystem;
using Bytes = std::vector<unsigned char>;

static bool Plain(const fs::path& p, bool directory) {
    const auto attr = GetFileAttributesW(p.c_str());
    return attr != INVALID_FILE_ATTRIBUTES && !(attr & FILE_ATTRIBUTE_REPARSE_POINT)
        && !!(attr & FILE_ATTRIBUTE_DIRECTORY) == directory;
}

static Bytes Read(const fs::path& p, size_t limit) {
    if (!Plain(p, false)) return {};
    std::ifstream in(p, std::ios::binary | std::ios::ate);
    const auto n = static_cast<std::streamoff>(in.tellg());
    if (n <= 0 || static_cast<unsigned long long>(n) > limit) return {};
    Bytes data(static_cast<size_t>(n));
    in.seekg(0);
    if (!in.read(reinterpret_cast<char*>(data.data()), n) || in.peek() != EOF) return {};
    return data;
}

static bool Matches(Bytes& data, const unsigned char* expected) {
    std::array<unsigned char,32> digest{};
    return !data.empty() &&
        BCRYPT_SUCCESS(BCryptHash(BCRYPT_SHA256_ALG_HANDLE, nullptr, 0, data.data(),
            static_cast<ULONG>(data.size()), digest.data(), static_cast<ULONG>(digest.size()))) &&
        std::equal(digest.begin(), digest.end(), expected);
}

static bool Store(const fs::path& path, const Bytes& data) {
    std::ofstream out(path, std::ios::binary | std::ios::out);
    out.write(reinterpret_cast<const char*>(data.data()), static_cast<std::streamsize>(data.size()));
    out.close();
    return out.good() && Read(path,data.size()) == data;
}

static void Snapshot(const fs::path& from, const fs::path& to) {
    const auto request = to / L"pending.rg";
    const auto marker = Read(request,64);
    if (marker.size() != 64 || !Plain(from,true)) return;
    auto main = Read(from / L"save.save",256u<<20);
    if (!Matches(main,marker.data())) return;
    auto lobby = Read(from / L"lobby.save",64u<<20);
    if (!Matches(lobby,marker.data()+32)) return;
    SYSTEMTIME t{};
    GetLocalTime(&t);
    wchar_t id[80]{};
    swprintf_s(id,L"%04u-%02u-%02u_%02u-%02u-%02u_%03u_%lu_reward",
        t.wYear,t.wMonth,t.wDay,t.wHour,t.wMinute,t.wSecond,t.wMilliseconds,GetCurrentProcessId());
    const auto folder = to / id;
    if (!fs::create_directory(folder)) return;
    // A snapshot becomes visible only when both copies and their manifest are complete.
    if (Store(folder/L"save.save",main) && Store(folder/L"lobby.save",lobby)
        && Store(folder/L"pair.rg",marker) && Read(request,64) == marker)
        fs::remove(request);
}

static void Protect(const fs::path& local) {
    const auto base = local / L"PywelEditor";
    const auto guard = base / L"RewardGuard";
    const auto save = local / L"Pearl Abyss" / L"CD" / L"save";
    if (!Plain(base,true) || !Plain(guard,true) || !Plain(save,true)) return;
    for (const auto& profile : fs::directory_iterator(guard)) {
        try {
            const auto account = save / profile.path().filename();
            if (!Plain(profile.path(),true) || !Plain(account,true)) continue;
            for (const auto& slot : fs::directory_iterator(profile.path())) {
                const auto name = slot.path().filename().wstring();
                if (name.size() < 5 || name.size() > 12 || name.compare(0,4,L"slot") ||
                    name.find_first_not_of(L"0123456789",4) != std::wstring::npos || !Plain(slot.path(),true)) continue;
                try { Snapshot(account / name,slot.path()); } catch (...) {}
            }
        } catch (...) {}
    }
}

extern "C" __declspec(dllexport) void InitializeASI() noexcept {
    try {
        wchar_t local[32768];
        const auto count = GetEnvironmentVariableW(L"LOCALAPPDATA",local,32768);
        if (count && count < 32768) Protect(local);
    } catch (...) {} // Missing folders or a locked save must not interrupt startup.
}
