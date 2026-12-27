using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class NexusClient
{
    internal sealed record PageInfo(string Description,string Category,string[] Tags,long Endorsements,
        long UniqueDownloads,long Views,bool Adult,int ImageCount,bool CanTranslate=false);
    // Never serialize the original image URLs or BBCode into the WebView.
    sealed record Gallery(int ModId,string[] Links,string[] Blurred,bool Adult);
    volatile Gallery? gallery;

    // Retain a bounded set of public, plain-text excerpts, never page HTML or URLs.
    // The UI requests the visible mod by ID. It cannot supply arbitrary text or a site.
    readonly Dictionary<int,string[]> translations=[];
    Mod PrepareTranslation(Mod mod)
    {
        lock(contentLock)translations.Remove(mod.Id);
        if(mod.Locked||mod.Details is not { } details)return mod;
        string Safe(string text)=>apiKey is {Length:>0} key?text.Replace(key,"",StringComparison.Ordinal):text;
        var parts=NexusTranslation.Prepare(Safe(PlainText(mod.Summary,600)),Safe(details.Description));
        if(parts.Length==0)return mod;
        lock(contentLock)
        {
            RequireApproved(mod);
            if(translations.Count>=32)translations.Remove(translations.Keys.First());
            translations[mod.Id]=parts;
        }
        return mod with {Details=details with {CanTranslate=true}};
    }

    internal string[] TranslationFor(int id)
    {
        lock(contentLock)
        {
            RequireApproved(id);
            if(id<=0||!translations.TryGetValue(id,out var parts))throw new IOException(
                Pick("请重新打开此 MOD 的英文介绍后再翻译。","Reopen the English mod description before translating."));
            return [..parts];
        }
    }

    const int MaxPreviewBytes=2<<20;
    const RegexOptions TextOptions=RegexOptions.CultureInvariant|RegexOptions.IgnoreCase|RegexOptions.NonBacktracking;
    static readonly Regex Embeds=new(
        @"\[(?:img|video|youtube|media|flash)\b[^\]]*\][\s\S]*?\[/(?:img|video|youtube|media|flash)\]|" +
        @"<(?:script|style|iframe)\b[^>]*>[\s\S]*?</(?:script|style|iframe)\s*>|<!--[\s\S]*?-->",TextOptions);
    static readonly Regex Breaks=new(
        @"</?(?:br|div|p|li|hr|h[1-6])\b[^>]*>|\[/?(?:br|list|quote|center|left|right|hr|h[1-6])\b[^\]]*\]",TextOptions);
    static readonly Regex Markup=new(
        @"</?[a-z][^<>]*>|\[/?(?:b|i|u|s|del|ins|spoiler|size|color|font|url|email|img|video|youtube|media|flash|code|pre|sub|sup|table|tr|td|th|line|align|justify|indent|attachment|float|strike)\b[^\]]*\]",TextOptions);
    static readonly Regex Controls=new(@"[\x00-\x08\x0B\x0C\x0E-\x1F\x7F\u200B-\u200F\u202A-\u202E\u2066-\u2069\uFEFF]",TextOptions);
    static readonly Regex Spaces=new(@"[^\S\n]+",TextOptions);
    static readonly Regex Newlines=new(@"(?: *\n *)+",TextOptions);

    static string PlainText(string value,int limit)
    {
        if(string.IsNullOrWhiteSpace(value))return "";
        var text=WebUtility.HtmlDecode(value).ReplaceLineEndings("\n");
        text=Embeds.Replace(text,"");
        text=Breaks.Replace(text,"\n");
        text=Markup.Replace(text,"").Replace("[*]","\n• ").Replace('<','＜').Replace('>','＞');
        text=Spaces.Replace(Controls.Replace(text,"")," ");
        text=Newlines.Replace(text,m=>m.Value.Count(c=>c=='\n')>1?"\n\n":"\n").Trim();
        if(text.Length<=limit)return text;
        int keep=limit-1;
        if(char.IsHighSurrogate(text[keep-1]))keep--;
        return text[..keep].TrimEnd()+"…";
    }

    static readonly Regex ImageName=new(@"^[0-9]+-[0-9a-zA-Z_-]+\.(?:jpg|jpeg|png|webp|gif)\z",TextOptions);
    static string? Thumbnail(JsonElement image,int modId,bool blurred=false)
    {
        // Restrict both the directory and the leaf name to this game's own mod. Match raw
        // strings so Uri normalization cannot turn encoded separators or ".." into valid paths.
        string id=modId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string shard=id.Length==1?id+"%2F":id[..2];
        string prefix=blurred?"https://images.nexusmods.com/mod-images/8969/tb/":"https://images.nexusmods.com/mod-images/8969/t/";
        string small=$"https://staticdelivery.nexusmods.com/mods/8969/images/thumbnails/{id}/";
        foreach(var key in blurred?new[]{"blurred_large_thumbnail_url","blurred_thumbnail_url"}:
            new[]{"large_thumbnail_url","thumbnail_url"})
        {
            if(Field(image,key) is not { ValueKind:JsonValueKind.String } field ||
               field.GetString() is not {Length:>0 and <=512} url)continue;
            var leaf=url[(url.LastIndexOf('/')+1)..];
            if(!leaf.StartsWith(id+"-",StringComparison.Ordinal)|| !ImageName.IsMatch(leaf))continue;
            if(!blurred&&url==small+leaf || url==prefix+$"large/{shard}/{id}/{leaf}" || url==prefix+$"med/{shard}/{id}/{leaf}")
                return url;
        }
        return null;
    }

    PageInfo? ReadPage(int id,JsonElement data)
    {
        gallery=null;
        try
        {
            var stats=Field(data,"stats");
            bool adult=Flag(data,"adult_content");
            var tags=new List<string>();
            if(Field(data,"tags") is {ValueKind:JsonValueKind.Array} list)
                foreach(var item in list.EnumerateArray().Take(64))
                {
                    string name=PlainText(Str(item,"name",256),80);
                    if(name.Length!=0&&!tags.Contains(name,StringComparer.OrdinalIgnoreCase))tags.Add(name);
                }
            var urls=new List<string>();
            var blurred=new List<string>();
            if(Num(data,"game_id")==8969 && Field(data,"adult_content").ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                void Add(JsonElement image)
                {
                    if(Thumbnail(image,id) is { } link && seen.Add(link[(link.LastIndexOf('/')+1)..]))urls.Add(link);
                    if(adult&&blurred.Count<20&&Thumbnail(image,id,true) is { } safe&&
                        !blurred.Contains(safe,StringComparer.OrdinalIgnoreCase))blurred.Add(safe);
                }
                Add(Field(data,"primary_image"));
                if(Field(data,"gallery_images") is {ValueKind:JsonValueKind.Array} images)
                    foreach(var image in images.EnumerateArray().Take(128))
                    {
                        if(urls.Count==20)break;
                        Add(image);
                    }
            }
            var info=new PageInfo(PlainText(Str(data,"description",65536),16000),
                PlainText(Str(Field(data,"category"),"name",256),100),tags.ToArray(),Num(stats,"endorsements"),
                Num(stats,"unique_downloads"),Num(stats,"views"),adult,urls.Count);
            if(urls.Count>0||blurred.Count>0)gallery=new(id,urls.ToArray(),blurred.ToArray(),adult);
            return info;
        }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or RegexMatchTimeoutException)
        {
            // Optional presentation data must never block validating or installing a file.
            return null;
        }
    }

    // A .png or .jpg Nexus thumbnail can be delivered as WebP. Check the response bytes
    // against a closed list of raster formats, rather than trusting a URL extension.
    static bool Raster(ReadOnlySpan<byte> data,string? type)
    {
        if(data.Length<24)return false;
        return type switch
        {
            "image/webp"=>data.StartsWith("RIFF"u8) && data[8..].StartsWith("WEBPVP8"u8) && data[15] is 32 or 76 or 88,
            "image/png"=>data.StartsWith(new byte[]{137,80,78,71,13,10,26,10}) && data[12..].StartsWith("IHDR"u8),
            "image/jpeg"=>data[0]==255 && data[1]==216 && data[2]==255 && data[^2]==255 && data[^1]==217,
            "image/gif"=>data.StartsWith("GIF87a"u8)||data.StartsWith("GIF89a"u8),
            _=>false
        };
    }

    public async Task<string?> Cover(int modId,int index,CancellationToken ct)
    {
        var page=gallery;
        if(page==null || modId!=page.ModId || index<0 || index>=page.Links.Length ||
            LockedAdult(modId) || page.Adult&&!Allowed(modId))return null;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(9));
        try
        {
            // The client disables cookies and redirects. Only Api() attaches credentials.
            using var result=await client.GetAsync(page.Links[index],HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            var headers=result.Content.Headers;
            var type=headers.ContentType?.MediaType?.ToLowerInvariant();
            if(result.StatusCode!=HttpStatusCode.OK || headers.ContentLength is <=0 or >MaxPreviewBytes ||
                type is not ("image/webp" or "image/jpeg" or "image/png" or "image/gif"))return null;
            await using var stream=await result.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer=new MemoryStream();
            await CopyLimited(stream,buffer,MaxPreviewBytes,timeout.Token);
            int size=(int)buffer.Length;
            if(!ReferenceEquals(page,gallery) || headers.ContentLength is long length && size!=length ||
                !Raster(buffer.GetBuffer().AsSpan(0,size),type))return null;
            return "data:"+type+";base64,"+Convert.ToBase64String(buffer.GetBuffer(),0,size);
        }
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return null;}
        catch(Exception e) when(e is HttpRequestException or IOException or InvalidDataException or FormatException){return null;}
    }
}
