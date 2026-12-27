using System.Reflection;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

// All browser destinations are decided in native code. A website, mod or save cannot
// select the provider, change the application's identity or complete an API login.
internal static class NexusLoginPolicy
{
    internal const string SignInPage = "https://users.nexusmods.com/auth/sign_in";
    internal const int MaxKeyLength = 2048;
    internal static string? ApplicationSlug()
    {
        // An unregistered build opens the personal-key settings directly.
        string? value=typeof(NexusLoginPolicy).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(x=>x.Key=="Pywel.NexusSso")?.Value;
        return value is not null && NexusSso.ValidSlug(value)?value:null;
    }

    internal static bool TrustedPage(string? value)
    {
        if(string.IsNullOrEmpty(value)||value.Length>16384||value.Contains('\\')||
           value.Any(char.IsControl)||!value.StartsWith("https://",StringComparison.OrdinalIgnoreCase)||
           !Uri.TryCreate(value,UriKind.Absolute,out var url)||url.Scheme!=Uri.UriSchemeHttps||
           url.UserInfo.Length!=0||!url.IsDefaultPort||url.HostNameType!=UriHostNameType.Dns)return false;
        int end=value.IndexOfAny(['/','?','#'],8);
        var authority=value.AsSpan(8,(end<0?value.Length:end)-8);
        if(authority.Contains('@')||authority.Contains('%')||authority.Contains(' '))return false;
        return url.Host is "www.nexusmods.com" or "users.nexusmods.com" or "nexusmods.com" or "next.nexusmods.com";
    }

    // Never echo callback parameters, verification links or account names in the toolbar.
    internal static string Origin(string? url)=>TrustedPage(url)?"https://"+new Uri(url!).Host:"";

    internal static bool IsHomeAfterSignIn(string? url,bool visitedLogin)=>
        visitedLogin&&TrustedPage(url)&&new Uri(url!) is { Host:"www.nexusmods.com" or "nexusmods.com", AbsolutePath:"/" or "/games", Query:"",Fragment:"" };

    internal static bool ValidKey(string text)=>text.Length is >=12 and <=MaxKeyLength &&
        text.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.' or '+' or '/' or '=' or '~') &&
        text.Any(char.IsAsciiLetterOrDigit);

    internal static string LoginError(Exception error)=>error switch
    {
        NexusClient.AccessError {Status:401 or 400} or ArgumentException =>
            Pick("请重新复制完整的 Personal API Key，勿使用密码、下载链接或其他管理器的密钥。",
                 "Copy the full Personal API Key. Do not enter a password, download link or another manager's key."),
        NexusClient.AccessError {Status:403} =>
            Pick("Nexus 拒绝了 API 访问。请在官网检查账号状态和密钥权限。",
                 "Nexus denied API access. Check your account and key permissions on Nexus."),
        NexusClient.AccessError {Status:429} =>
            Pick("Nexus 请求过于频繁，请稍后再试。","Nexus rate limit reached. Try again later."),
        _ => Pick("无法验证密钥。请检查网络或稍后重试。","Could not verify the key. Check your connection and try again.")
    };
}
