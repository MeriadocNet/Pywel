using System.Text;
using System.Text.RegularExpressions;

namespace Pywel;

// Only public, already plain-text descriptions are eligible. No service is called here.
internal static class NexusTranslation
{
    const string Prefix="https://translate.google.com/?sl=en&tl=zh-CN&text=",Suffix="&op=translate";
    const int MaxUrl=1900;
    const RegexOptions Options=RegexOptions.CultureInvariant|RegexOptions.IgnoreCase|RegexOptions.NonBacktracking;
    static readonly Regex Links=new(
        @"(?:\b[a-z][a-z0-9+.-]*://|//|\b(?:https?|nxm)%3a%2f%2f|\bwww\.|\bmailto:)\S*|" +
        @"\b(?:[\w-]+\.)+(?:[a-z]{2,}/|(?:com|net|org|io|co|gg|me|dev|app|info|de|fr|uk|cn|ru|jp|tools|example|invalid)\b)\S*|" +
        @"\S*@\S+|\S*[?&#][\w.-]+(?:=|%3d)\S*|\b[a-z]:[\\/]Users[\\/][^\n]*",Options);
    static readonly Regex Secrets=new(
        @"\b(?:(?:x-)?api[ _-]?key|key|user[ _-]?id|(?:(?:refresh|access|auth)[ _-]?)?token|secret|password|passwd|" +
        @"authorization|cookie|session(?:[ _-]?id)?|expires|sig(?:nature)?)[""'\t ]*(?:=|:|%3d)[^\n]*|" +
        @"\b(?:bearer|api[ _-]?key|password)[ \t]+\S+|\b(?:ghp_|github_pat_|sk-|eyJ[\w-]+\.)\S+",Options);
    static readonly Regex Words=new(@"\p{L}+",Options);
    static readonly Regex Spaces=new(@"[^\S\n]+",Options);
    static readonly Regex White=new(@"\s+",Options);

    // Prefer clear English prose or recognisable short mod descriptions over guessing
    // from a Latin alphabet, a game title, version numbers or a plugin extension.
    static HashSet<string> Vocabulary(string words)=>new(words.Split(' '),StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> English=Vocabulary(
        "the this these those is are was be has have it its your you my our we they to by with without from for " +
        "and or that which how can will on into of all now any more no not only in out after before instead " +
        "add adds adjust adjusts allow allows change changes custom new better improved improves increase increases " +
        "reduce reduces remove removes disable disables enable enables replace replaces fix fixes hide hides skip " +
        "unlock unlocks unlimited infinite faster slower higher lower makes swap rework overhaul tweak tweaks " +
        "hello welcome world description features simple lightweight enhanced boosts boost changer slider unlocker preset " +
        "always show compass dynamic weather fast travel anywhere reduced zoom distance " +
        "install uninstall copy paste drop extract download place open run press use using set requires support supports " +
        "works please thanks update updated folder files save saves settings button key hotkey mouse camera weapons " +
        "damage weight carry inventory stamina health speed movement combat horse mounts armor armour outfit enemies " +
        "skills map fog loot crafting money shadows lighting graphics visuals textures intro cutscenes loading screen");
    static readonly HashSet<string> Other=Vocabulary(
        "ce cette les une des pour vous dans avec sans votre ajoute permet jeu traduction améliore français bonjour " +
        "das den ein eine dieser diese dieses für und mit nicht ist spiel fügt erhöht verbessert deutsche übersetzung " +
        "este esta los una que para con por las el juego añade mejora permite español traducción " +
        "questo questa il gli nel della aggiunge rimuove migliora gioco italiano traduzione " +
        "esse uma não jogo adiciona melhora arquivos tradução jest oraz gry için oyun een vertaling");

    static string Clean(string? value)
    {
        if(string.IsNullOrWhiteSpace(value))return "";
        string text=Links.Replace(value.ReplaceLineEndings("\n"),"");
        text=Spaces.Replace(Secrets.Replace(text,"")," ");
        return text.Replace(" \n","\n").Replace("\n ","\n").Trim();
    }

    internal static bool IsEnglish(string? text)=>EnglishText(Clean(text));
    static bool EnglishText(string text)
    {
        foreach(var r in text.EnumerateRunes())
            if(r==Rune.ReplacementChar || Rune.IsLetter(r)&&r.Value>0x024f&&r.Value is not (>=0x1e00 and <=0x1eff))
                return false;
        int hits=0,words=0;
        foreach(string line in text.Split('\n'))
        {
            int english=0,other=0;
            foreach(Match word in Words.Matches(line))
            {
                words++;
                if(English.Contains(word.Value))english++;
                if(Other.Contains(word.Value))other++;
            }
            if(other>=2||other==1&&english==0)return false;
            hits+=english;
        }
        return hits>0&&(words<24||hits*20>=words);
    }

    internal static string[] Prepare(string? summary,string? description)
    {
        string a=Clean(summary),b=Clean(description);
        string first=White.Replace(a," "),second=White.Replace(b," ");
        string text=second.Contains(first,StringComparison.OrdinalIgnoreCase)?b:
            first.Contains(second,StringComparison.OrdinalIgnoreCase)?a:a+"\n\n"+b;
        if(!EnglishText(text))return [];

        // Count percent-encoded UTF-8 bytes, keeping whitespace so parts rejoin losslessly.
        var parts=new List<string>();
        for(int start=0;start<text.Length;)
        {
            int end=start,paragraph=start,line=start,word=start,budget=MaxUrl-Prefix.Length-Suffix.Length;
            bool hasText=false;
            while(end<text.Length)
            {
                var r=Rune.GetRuneAt(text,end);
                int size=r.IsAscii&&(char.IsAsciiLetterOrDigit((char)r.Value)||r.Value is '-' or '_' or '.' or '~')
                    ?1:3*r.Utf8SequenceLength;
                if(size>budget)break;
                budget-=size;
                end+=r.Utf16SequenceLength;
                if(!Rune.IsWhiteSpace(r)){hasText=true;continue;}
                if(!hasText)continue;
                word=end;
                if(r.Value=='\n')
                {
                    if(line==end-1&&line>start)paragraph=end;
                    line=end;
                }
            }
            if(end<text.Length)end=paragraph>start?paragraph:line>start?line:word>start?word:end;
            string part=text[start..end];
            if(!string.IsNullOrWhiteSpace(part))parts.Add(part);
            start=end;
        }
        return parts.ToArray();
    }

    internal static string Url(string part)
    {
        if(string.IsNullOrWhiteSpace(part)||part.Length>MaxUrl)throw new ArgumentException(nameof(part));
        string url=Prefix+Uri.EscapeDataString(part)+Suffix;
        return url.Length<=MaxUrl?url:throw new ArgumentException(nameof(part));
    }

    // The private viewer only follows Google Translate and its consent step.
    internal static bool TrustedPage(string? input)
    {
        if(string.IsNullOrEmpty(input)||input.Length>16384||input.Contains('\\')||
           input.Any(char.IsControl)||!input.StartsWith("https://",StringComparison.OrdinalIgnoreCase)||
           !Uri.TryCreate(input,UriKind.Absolute,out var uri)||!uri.IsDefaultPort||uri.UserInfo!=""||
           uri.Host is not ("translate.google.com" or "consent.google.com"))return false;
        int end=input.IndexOfAny(['/','?','#'],8);
        var authority=input[8..(end<0?input.Length:end)];
        return authority.Equals(uri.Host,StringComparison.OrdinalIgnoreCase)||
            authority.Equals(uri.Host+":443",StringComparison.OrdinalIgnoreCase);
    }
}
