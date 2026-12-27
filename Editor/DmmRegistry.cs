using System.Text;
using System.Text.Json;
using static Pywel.ModFiles;

namespace Pywel;

// DMM owns these names. File stems and folder names are local aliases only.
internal sealed record DmmRegistration(string Title,string Author,string Version,int Nexus,string[] Aliases)
{
    static string Value(JsonElement element,params string[] keys)
    {
        if(element.ValueKind!=JsonValueKind.Object)return "";
        foreach(var key in keys)
        foreach(var field in element.EnumerateObject())
        {
            if(!Ignore.Equals(field.Name,key) || field.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number))continue;
            var value=field.Value.ToString().Trim();
            if(value.Length is >0 and <=512 && !value.Any(char.IsControl))return value;
        }
        return "";
    }
    public static bool Read(string file,out DmmRegistration result,bool descriptor=false)
    {
        result=new("","","",0,[]);
        try
        {
            var text=Text(file,8<<20);
            if(text==null)return false;
            using var doc=JsonDocument.Parse(text,new JsonDocumentOptions{AllowTrailingCommas=true,CommentHandling=JsonCommentHandling.Skip});
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object)return false;
            var info=root.EnumerateObject().FirstOrDefault(x=>Ignore.Equals(x.Name,"modinfo")||Ignore.Equals(x.Name,"mod_info")).Value;
            if(info.ValueKind!=JsonValueKind.Object)
            {
                if(!descriptor)return false;
                info=root;
            }
            var title=Value(info,"title","name","displayName","modName");
            string other=Value(info,"name","displayName","modName");
            var author=Value(info,"author","authorName");
            int nexus=0;
            foreach(var source in new[]{info,root})
            {
                foreach(var key in new[]{"nexus_url","nexusUrl","nexus_mod_url","nexus_id","nexusId","nexus_mod_id","nexusModId","nexus"})
                {
                    int candidate=NexusClient.ParseId(Value(source,key));
                    if(candidate==0)continue;
                    if(nexus!=0 && candidate!=nexus)return false;
                    nexus=candidate;
                }
            }
            result=new(title,author,Value(info,"version","modVersion"),nexus,
                new[]{title,other}.Where(x=>x!="").Distinct(Ignore).ToArray());
            return descriptor||title!=""||nexus>0;
        }
        catch(Exception e) when(e is JsonException or ArgumentException or InvalidOperationException){return false;}
    }

    public static Dictionary<string,string[]> ConfigNames(DmmSite site)
    {
        var entries=new Dictionary<string,HashSet<string>>(Ignore);
        try
        {
            using var doc=JsonDocument.Parse(Text(Path.Combine(site.Folder,"config.json"),16<<20)??"{}");
            foreach(var key in new[]{"activeBrowserMods","activeMods","definitiveLoadOrder"})
            {
                if(!doc.RootElement.TryGetProperty(key,out var list) || list.ValueKind!=JsonValueKind.Array)continue;
                foreach(var item in list.EnumerateArray().Take(50000))
                {
                    if(item.ValueKind!=JsonValueKind.String)continue;
                    string value=item.GetString()!.Replace('\\','/').Trim();
                    bool browser=value.StartsWith("browser:",StringComparison.OrdinalIgnoreCase);
                    if(browser)value=value[8..];
                    if(value.Length is 0 or >512||!Safe(value))continue;
                    string[] parts=value.Split('/');
                    // DMM browser registrations have the form folder/display name.
                    if(parts.Length>2 || parts.Length==1&&!browser && key!="activeMods")continue;
                    if(!entries.TryGetValue(parts[0],out var names))entries.Add(parts[0],names=new(Ignore));
                    if(key=="activeBrowserMods" && parts.Length==2)names.Add(parts[1]);
                }
            }
        }
        catch(Exception e) when(e is JsonException or InvalidOperationException or ArgumentException){}
        return entries.ToDictionary(pair=>pair.Key,pair=>pair.Value.Take(24).ToArray(),Ignore);
    }

    public void Apply(ModItem item,string dir,string? plugin,string[] configNames,bool multi)
    {
        item.DmmSource=dir;
        item.MultiplePlugins=multi;
        item.DmmPlugin=plugin;
        item.RegisteredName=Title!=""?Title:configNames.FirstOrDefault();
        item.RegisteredAuthor=Author==""?null:Author;
        item.NexusId=Nexus;
        item.Aliases=Aliases.Concat(configNames).Concat([Path.GetFileName(dir),plugin??"",item.Filename])
            .Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct(Ignore).ToArray();
        if(item.RegisteredName!=null)item.Name=multi?item.RegisteredName+" · "+item.Filename:item.RegisteredName;
        if(Version!="")item.Version=Version;
    }
}
