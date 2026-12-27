using Pywel;

internal static class NexusTranslationTests
{
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("Nexus translation · "+reason);
    }

    static void RoundTrip(string text)
    {
        const string start="https://translate.google.com/?sl=en&tl=zh-CN&text=",end="&op=translate";
        var parts=NexusTranslation.Prepare(null,text);
        Check(parts.Length>1&&string.Concat(parts)==text,"partition lost whitespace or characters");
        foreach(string part in parts)
        {
            string url=NexusTranslation.Url(part);
            Check(url.Length<=1900&&url.StartsWith(start,StringComparison.Ordinal)&&url.EndsWith(end,StringComparison.Ordinal),
                "unexpected destination or oversized URL");
            string payload=url[start.Length..^end.Length];
            Check(!payload.Contains('&')&&!payload.Contains('#')&&Uri.UnescapeDataString(payload)==part,
                "query injection, incorrect UTF-8 encoding or split surrogate");
        }
    }

    public static void Run()
    {
        Check(NexusTranslation.TrustedPage(NexusTranslation.Url("Use the map & check the game."))&&
            NexusTranslation.TrustedPage("https://consent.google.com/m")&&
            NexusTranslation.TrustedPage("https://TRANSLATE.GOOGLE.COM:443/"),"official top-level destinations");
        foreach(string? url in new string?[]{null,"","about:blank","data:text/plain,text","file:///tmp/address",
            "javascript:void(0)","http://translate.google.com/","https://google.com/",
            "https://translate.google.com.example.invalid/","https://translate.google.com@bad.invalid",
            "https://translate.google.com:4430/","https://@translate.google.com/","https://translate.google.com./",
            "https://www.nexusmods.com/","https://example.invalid/?return=https://translate.google.com/",
            "https://translate.google.com\\@example.invalid/","https://translate.google.com/\r\n"})
            Check(!NexusTranslation.TrustedPage(url),"external or non-TLS navigation");
        foreach(string text in new[]{
            "Infinite stamina", "No intro", "Better camera", "Faster loading screens", "FPS Boost",
            "A simple lightweight ReShade preset.", "FOV slider", "Camera unlocker","Fast travel anywhere",
            "This mod regenerates stamina.\nTen points per second.\nCredits: José del Río @private",
            "Adds 25 new weapons for Kliff, Damiane & Oongka. 🗡️",
            "Removes the stamina cost of sprinting and climbing.",
            "Disable motion blur, VSync and depth of field (DoF) — DX12 only.",
            "Drop dinput8.dll and FOVFix.asi into Crimson Desert/bin64.\nOpen settings.ini and press F10.",
            "4K HD texture overhaul + UI tweaks • HDR, DLSS 4.5, FPS +15%",
            "Compatible with DMM v2.1, Ultimate ASI Loader & ReShade. No DLC required!",
            "This mod’s hotkey can be changed in the .ini file. 🎮",
            "Use Ctrl+F2 to hide the HUD.\nCredits: José da Silva, François Müller & Anne-Marie.",
            "Download the latest version from https://example.invalid/download?token=fixture",
            "Drag & drop into bin64/plugins. See nexusmods.com/crimsondesert/mods/42 for details."
        })
            Check(NexusTranslation.IsEnglish(text)&&NexusTranslation.Prepare(text,null).Length>0,"English description rejected: "+text);
        foreach(string? text in new string?[]{
            null,"","   ","v1.5.0 • HDR + DLSS 4.5","DMM / ASI / FPS","123 🔥 🐎",
            "https://example.invalid/this-mod-adds-new-weapons","这是一个加强马匹速度的模组。",
            "This mod adds more weapons. 中文说明","简体中文\nInstall with DMM.",
            "インベントリの上限を増やします。","Этот мод добавляет новое оружие.",
            "Ce mod améliore les textures du jeu.","Une traduction française pour Crimson Desert.",
            "Diese Mod verbessert die Grafik und erhöht die Leistung.",
            "Questa mod aggiunge nuove armi e migliora il gioco.",
            "Este mod mejora los gráficos del juego y añade nuevas armas.",
            "Este mod adiciona novos itens ao jogo.","This is an English summary.\nCe mod ajoute des armes.",
            "This is an English summary. Ce mod ajoute des armes.","Dit is een vertaling van de mod.",
            "Broken \ud83d description with an unpaired surrogate."
        })
            Check(!NexusTranslation.IsEnglish(text)&&NexusTranslation.Prepare(null,text).Length==0,"non-English or invalid text accepted");

        const string intro="Adds a new armor set.";
        Check(NexusTranslation.Prepare(intro,"纯中文介绍").Length==0&&
            NexusTranslation.Prepare(intro,"Rimuove la nebbia dalla mappa.").Length==0&&
            NexusTranslation.Prepare("Ce mod ajoute des armes.",intro).Length==0,"non-English field slipped through");
        Check(NexusTranslation.Prepare("  ADDS  a new armor set.  ",intro+"\r\nInstall with DMM.") is [var full]&&
            full==intro+"\nInstall with DMM.","duplicate introduction or line endings");
        Check(NexusTranslation.Prepare(intro,intro) is [intro]&&
            NexusTranslation.Prepare(intro,"No DLC required.") is [var both]&&both==intro+"\n\nNo DLC required.",
            "duplicate or missing field");
        const string clean="Install the mod with DMM.\nKeep Demo.asi and config.ini.";
        string[] confidential={
            "nxm://crimsondesert/mods/42/files/7?key=private&expires=123&user_id=456",
            "HTTPS://users.nexusmods.com/auth?code=private#profile","//example.invalid/private",
            "www.example.invalid/private", "discord.gg/private", "https%3A%2F%2Fexample.invalid%2Fprivate",
            "private@example.invalid", "@private", "?user=private&foo=123","/download?secret=private",
            "API_KEY=private","Authorization: Bearer private","token=private","Password: private",
            "X-Api-Key: private","session_id=private","auth-token=private","example.xyz/private",
            "user_id: private", "ghp_private", "Bearer private", @"C:\Users\private\Desktop\mod.asi"
        };
        var safe=string.Concat(NexusTranslation.Prepare(clean,string.Join("\n",confidential)));
        Check(safe==clean&&!safe.Contains("private"),"sensitive link or private account information in translation");

        var paragraph=string.Concat(Enumerable.Repeat("This mod increases movement speed. ",23)).TrimEnd();
        var lines=string.Join("\n\n",Enumerable.Repeat(paragraph,4));
        var chunks=NexusTranslation.Prepare("",lines);
        Check(chunks.Length>1&&chunks.SkipLast(1).All(p=>p.EndsWith("\n\n",StringComparison.Ordinal)),"paragraph split");
        var sentence=string.Concat(Enumerable.Repeat("Use Ctrl+S to save & reload #1. ",210)).TrimEnd();
        Check(NexusTranslation.Prepare(null,sentence).SkipLast(1).All(p=>p.EndsWith(' ')),"split an ordinary word");
        RoundTrip(lines);
        RoundTrip(sentence);
        RoundTrip("Install this mod. "+new string('x',4200));
        RoundTrip("Use this mod. "+string.Concat(Enumerable.Repeat("🔥🗡️👨‍💻",450)));
        RoundTrip("This mod is for you. "+string.Concat(Enumerable.Repeat("+#&/%=?!~",610)));
        string edge="The "+new string('x',1900-NexusTranslation.Url("The ").Length);
        Check(NexusTranslation.Prepare(null,edge) is [var exact]&&NexusTranslation.Url(exact).Length==1900,
            "exact size limit");
        string token=new('x',1901-NexusTranslation.Url("x").Length);
        RoundTrip("Install this mod. "+token+"\n\n"+token);
        try{NexusTranslation.Url(new string('x',1900));}
        catch(ArgumentException){return;}
        throw new InvalidOperationException("Nexus translation accepted an oversized direct URL");
    }
}
