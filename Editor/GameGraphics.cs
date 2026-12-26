using CDSE.Core.Archives;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

// Read the installed Windows presets. Use only the explicit whitelist below,
// never copy whole option groups (they also contain camera, UI and display settings).
internal sealed class GameGraphics
{
    internal const int MaxSize=1024*1024;
    internal sealed record Setting(string Key,string Before,string After);
    internal sealed record Edit(byte[] Original,byte[] Updated,Setting[] Settings);
    readonly XDocument settings;
    readonly byte[] original;
    readonly XElement option;
    readonly Dictionary<string,Dictionary<string,XElement>> presets=[];
    readonly Dictionary<string,XElement> sections=[];
    const string Video="_videoOption",Resolution="_resolutionOption",Graphics="_graphicsOption";

    static InvalidDataException Unknown()=>new(Pick("无法识别当前 Windows 画质配置或游戏预设，已禁止写入。请先在游戏中保存一次设置。",
        "Unsupported Windows graphics settings or presets. Writing is disabled. Save options in the game first."));
    static XDocument Parse(byte[] bytes)
    {
        if(bytes.Length is 0 or >MaxSize*4)throw Unknown();
        using var ms=new MemoryStream(bytes);
        using var xml=XmlReader.Create(ms,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxSize*4});
        return XDocument.Load(xml,LoadOptions.PreserveWhitespace);
    }
    internal static byte[] Platform(string game)=>new GameFiles(game).Read("0011","miscellaneous/engineoptionplatform.xml");
    static XElement? Find(XElement? parent,string key)
    {
        var fields=parent?.Elements().Where(n=>(string?)n.Attribute("Name")==key).Take(2).ToArray();
        if(fields?.Length>1)throw Unknown();
        return fields?.FirstOrDefault();
    }
    public GameGraphics(byte[] bytes,byte[] platform)
    {
        original=bytes;
        if(bytes.Length>MaxSize||bytes.Contains((byte)0))throw Unknown();
        settings=Parse(bytes);
        var root=settings.Root;
        var templates=Parse(platform).Root;
        if(root?.Name!="EngineOptionSave" || templates?.Name!="EngineOptionPlatform" ||
            (string?)root.Attribute("ReflectObjectXMLDataVersion")!="9"||
            (string?)templates.Attribute("ReflectObjectXMLDataVersion")!="9"||
            settings.Declaration?.Encoding is string enc&&!enc.Equals("UTF-8",StringComparison.OrdinalIgnoreCase))throw Unknown();
        option=Find(root,"_option")??throw Unknown();
        if(option.Name!="EngineOption"|| (string?)option.Attribute("Template")!="/OS_M_Windows::Default.engineoption")throw Unknown();
        foreach(string section in new[]{Video,Resolution,Graphics})
        {
            var vector=Find(templates,section.Replace("Option","Groups"))??throw Unknown();
            var defaults=vector.Elements().Where(e=>e.Attribute("_osPlatform")==null);
            string group=section switch {Video=>"EngineOptionVideo",Resolution=>"EngineOptionResolution",_=>"EngineOptionGraphics"};
            foreach(var wrapper in defaults)
            {
                string level=(string?)wrapper.Attribute("_customName")??"";
                if(level!=""&&(section!=Graphics||!QualityAdvisor.Levels.Contains(level)))continue;
                var source=wrapper.Element(group)??throw Unknown();
                presets[section+level]=source.Elements().Where(n=>n.Attribute("Name")!=null)
                    .ToDictionary(n=>(string)n.Attribute("Name")!);
            }
            var node=Find(option,section)??new XElement(group,new XAttribute("Name",section));
            if(node.Name!=group||!presets.ContainsKey(section))throw Unknown();
            if(section==Graphics&&node.Parent==null)node.SetAttributeValue("Template","/OS_M_Windows::Default.engineoptiongraphics");
            sections[section]=node;
        }
        if(QualityAdvisor.Levels.Any(q=>!presets.ContainsKey(Graphics+q)))throw Unknown();
    }

    public (int Width,int Height)? GameSize()
    {
        if((string?)Find(sections[Resolution],"_displayType")?.Attribute("_select")=="Borderless")return null;
        string saved=(string?)Find(sections[Resolution],"_maximumRenderTargetSizeOrNone")?.Attribute("_select")??"";
        var match=Regex.Match(saved,@"^(\d{3,5})[xX](\d{3,5})$");
        if(!match.Success)return null;
        int w=int.Parse(match.Groups[1].Value),h=int.Parse(match.Groups[2].Value);
        return w is >=640 and <=16384 && h is >=480 and <=16384?(w,h):null;
    }

    static string AttributeOf(XElement node)=>node.Name.LocalName switch {
        "EnumSelectQualityLevel" or "EnumSelectResolutionScale"=>"_select",
        "OptionBool" or "OptionStringVector"=>"_value",_=>throw Unknown()
    };
    static string Value(XElement n)=>(string?)n.Attribute(AttributeOf(n))??(n.Name=="OptionBool"?"False":throw Unknown());

    public Edit Plan(QualityAdvisor.Advice a,VideoCard gpu)
    {
        var panel=settings.Root!;
        string oldPreset=(string?)panel.Attribute("_selectPreset")??"";
        if(oldPreset!=""&&oldPreset!="Custom"&&!QualityAdvisor.Levels.Contains(oldPreset))throw Unknown();
        List<Setting> fields=[];
        void Set(string section,string key,string value)
        {
            var group=sections[section];
            var entry=Find(group,key);
            if(!presets[section].TryGetValue(key,out var prototype)||entry!=null&&entry.Name!=prototype.Name)throw Unknown();
            string attr=AttributeOf(prototype);
            var basis=section==Graphics&&QualityAdvisor.Levels.Contains(oldPreset)?presets[Graphics+oldPreset]:presets[section];
            string before=entry==null?Value(basis[key]):(string?)entry.Attribute(attr)??(entry.Name=="OptionBool"?"False":"");
            fields.Add(new(key,before,value));
            // Avoid materializing untouched inherited values. When a named preset is
            // replaced by Custom, persist any value that differs from the default.
            if(before==value&&(entry!=null||Value(prototype)==value))return;
            if(group.Parent==null)
            {
                option.Add(new XText("\n\t\t"),group,new XText("\n\t"));
            }
            option.SetAttributeValue("_check_"+section,"True");
            if(entry==null)
            {
                entry=new(prototype.Name,new XAttribute("Name",key));
                if(group.LastNode is XText last && string.IsNullOrWhiteSpace(last.Value))
                    last.AddBeforeSelf(new XText("\n\t\t\t"),entry);
                else group.Add(new XText("\n\t\t\t"),entry,new XText("\n\t\t"));
            }
            entry.SetAttributeValue(attr,value);
        }
        void Graphic(string key,int level)
        {
            if(!presets[Graphics+QualityAdvisor.Levels[level]].TryGetValue(key,out var node))throw Unknown();
            string selected=Value(node);
            if(!(QualityAdvisor.Levels.Contains(selected)||selected is "True" or "False" or "Off"))throw Unknown();
            Set(Graphics,key,selected);
        }
        void Flag(string section,string name,bool on)=>Set(section,name,on?"True":"False");
        int q=a.Quality;
        foreach(string part in new[]{"model","texture","shadow","lighting","reflection","water","foliageDensity",
            "volumetricFog","effect","simulation","postProcessing"})
        {
            int level=part switch {
                "texture"=>a.Textures, "shadow" or "volumetricFog"=>a.Shadows,
                "simulation"=>a.Simulation, "model" or "foliageDensity"=>Math.Min(q,a.Simulation+1),_=>q
            };
            Graphic(part=="foliageDensity"?"_foliageDensityLevelSelect":"_"+part+"QualityLevelSelect",level);
        }
        Graphic("_displacementScale",q);
        Graphic("_enableAdvancedWeatherEffect",q);
        Graphic("_enableSmallScaleAutoplacement",Math.Min(q,a.Simulation));
        Flag(Graphics,"_enableRaytracing",a.RayTracing);
        Flag(Graphics,"_enableEnhancedRaytracing",a.Enhanced);
        Flag(Graphics,"_enableRaytracedDirectionalLightShadows",a.Enhanced&&q==5&&a.Goal=="detail");
        Flag(Video,"_enableRayReconstruction",a.Reconstruction);
        bool NvidiaMode(string section,string key)=>((string?)Find(sections[section],key)?.Attribute("_value"))?.StartsWith("NVIDIA ",StringComparison.OrdinalIgnoreCase)==true;
        if(a.Dlss || gpu.Rtx==0&&NvidiaMode(Resolution,"_upscaleModeSelect"))
        {
            Set(Resolution,"_upscaleModeSelect",a.Dlss?"NVIDIA DLSS 4.5":"None");
            Set(Resolution,"_upscaleResolution",a.Scale);
        }
        if(a.Dlss||NvidiaMode(Video,"_frameGenerationModeSelect"))
        {
            Set(Video,"_frameGenerationModeSelect",a.Generation?"NVIDIA DLSS Frame Generation":"None");
            Flag(Video,"_dynamicMultiFrameGeneration",a.Dynamic);
            if(a.Generation)Set(Video,"_numFramesToGenerate","2");
            if(Find(sections[Video],"_enableFrameGeneration")!=null)Flag(Video,"_enableFrameGeneration",a.Generation);
        }
        if(a.Dlss)Flag(Video,"_enableNvidiaReflex",true);
        else if(gpu.Rtx==0&&Find(sections[Video],"_enableNvidiaReflex")!=null)Flag(Video,"_enableNvidiaReflex",false);
        if(fields.All(f=>f.Before==f.After))return new(original,original,fields.ToArray());
        fields.Insert(0,new("_selectPreset",oldPreset,"Custom"));
        panel.SetAttributeValue("_selectPreset","Custom");
        using var output=new MemoryStream();
        var format=new XmlWriterSettings{
            Encoding=new UTF8Encoding(original.AsSpan().StartsWith(Encoding.UTF8.Preamble)),
            OmitXmlDeclaration=settings.Declaration==null,Indent=false,NewLineHandling=NewLineHandling.Replace,
            NewLineChars=original.AsSpan().IndexOf("\r\n"u8)>=0?"\r\n":"\n"
        };
        using(var writer=XmlWriter.Create(output,format))settings.Save(writer);
        byte[] updated=output.ToArray();
        if(updated.Length>MaxSize||Parse(updated).Root?.Name!="EngineOptionSave")throw Unknown();
        return new(original,updated,fields.ToArray());
    }
}
