using System.Text;
using System.Xml.Linq;
using Pywel;

internal static class GraphicsStoreTests
{
    static void Check(bool ok, string zh, string en)
    {
        if (!ok) throw new InvalidOperationException(Lang.Pick(zh, en));
    }

    static void Reject<T>(Action action, string zh, string en) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException(Lang.Pick(zh, en));
    }

    // Portable graphics tests do not need a game, benchmark, save or DXGI device.
    // The full save suite additionally reads the installed Windows option schema.
    static byte[] SimulatedPlatform()
    {
        static XElement Field(string type,string key,string value)=>new(type,new XAttribute("Name",key),
            new XAttribute(type.StartsWith("Enum",StringComparison.Ordinal)?"_select":"_value",value));
        static XElement Options(string type,string? level,params object[] rows)=>
            new("Group",level==null?null:new XAttribute("_customName",level),new XElement("EngineOption"+type,rows));
        static XElement Group(string name,params object[] rows)=>new("Vector",new XAttribute("Name","_"+name+"Groups"),rows);
        static XElement Level(string? level)
        {
            var fields=new[]{"model","texture","shadow","lighting","reflection","water","volumetricFog","effect","simulation"}
                .Select(k=>Field("EnumSelectQualityLevel","_"+k+"QualityLevelSelect",level??"Ultra"));
            return Options("Graphics",level,fields,Field("EnumSelectQualityLevel","_foliageDensityLevelSelect",level??"Ultra"),
                Field("OptionStringVector","_postProcessingQualityLevelSelect",level??"Ultra"),
                Field("OptionStringVector","_displacementScale","High"),
                new[]{"AdvancedWeatherEffect","SmallScaleAutoplacement","Raytracing","EnhancedRaytracing","RaytracedDirectionalLightShadows"}
                    .Select(k=>Field("OptionBool","_enable"+k,"False")));
        }
        var root=new XElement("EngineOptionPlatform",new XAttribute("ReflectObjectXMLDataVersion",9),
            Group("graphics",Level(null),QualityAdvisor.Levels.Select(Level)),
            Group("resolution",Options("Resolution",null,Field("OptionStringVector","_upscaleModeSelect","None"),
                Field("EnumSelectResolutionScale","_upscaleResolution","Off"))),
            Group("video",Options("Video",null,Field("OptionStringVector","_frameGenerationModeSelect","None"),
                Field("OptionStringVector","_numFramesToGenerate","4"),Field("OptionBool","_dynamicMultiFrameGeneration","False"),
                Field("OptionBool","_enableRayReconstruction","False"),Field("OptionBool","_enableNvidiaReflex","False"))));
        return Encoding.UTF8.GetBytes(root.ToString());
    }

    public static void Run(string temp,string? home=null)
    {
        string root = Path.Combine(temp, "graphics-" + Guid.NewGuid().ToString("N"));
        var card = new VideoCard(0, "GeForce RTX 5080", 0x10de, 0, 16384, true, true, 2560, 1440, 144, 50, 61500);
        TestInstaller(Path.Combine(root, "dlss"), card);

        var platform = home==null ? SimulatedPlatform() : GameGraphics.Platform(LocalAssets.Installed(home)!.game);
        var store = new GraphicsStore(Path.Combine(root, "local"));
        Directory.CreateDirectory(Path.GetDirectoryName(store.PathName)!);
        const string xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <EngineOptionSave ReflectObjectXMLDataVersion="9" _selectPreset="Low">
              <EngineOption Name="_option" Template="/OS_M_Windows::Default.engineoption">
                <EngineOptionLanguage Name="_languageOption"><OptionString Name="_language" _value="zh-CN" /></EngineOptionLanguage>
                <EngineOptionControl Name="_controlOption"><OptionBool Name="_invertY" _value="True" /></EngineOptionControl>
                <EngineOptionVideo Name="_videoOption">
                  <OptionFloat Name="_cameraShake" _value="0.37" />
                </EngineOptionVideo>
                <EngineOptionResolution Name="_resolutionOption">
                  <OptionStringVector Name="_upscaleModeSelect" _value="None">
                    <Vector Name="_values"><String _value="None" /><String _value="NVIDIA DLSS 4.5" /></Vector>
                  </OptionStringVector>
                </EngineOptionResolution>
                <EngineOptionGraphics Name="_graphicsOption" Template="/OS_M_Windows::Default.engineoptiongraphics">
                  <OptionBool Name="_enableRaytracing" _value="False" />
                </EngineOptionGraphics>
              </EngineOption>
            </EngineOptionSave>
            """;
        byte[] original = Encoding.UTF8.GetBytes("\uFEFF" + xml.ReplaceLineEndings("\r\n"));
        File.WriteAllBytes(store.PathName, original);
        var advice = new QualityAdvisor.Advice(2560, 1440, "game", 90, "balanced", 4, 4,
            3, 4, 3, 2, 12000, 9000, false, true, false, true, true, false, true, "67%", []);
        var edit = new GameGraphics(store.Read(), platform).Plan(advice, card);
        Check(edit.Original.SequenceEqual(original) && store.Read().SequenceEqual(original) && !Directory.Exists(store.Backups),
            "预览改写了原设置或创建了备份", "Preview changed the original settings or created backups");

        static XElement Parse(byte[] bytes) => XElement.Load(new MemoryStream(bytes));
        static XElement Field(XElement root, string name) => root.Descendants().Single(e => (string?)e.Attribute("Name") == name);
        var before = Parse(original);
        var after = Parse(edit.Updated);
        Check((string?)after.Attribute("_selectPreset") == "Custom" &&
            (string?)Field(after, "_enableRaytracing").Attribute("_value") == "True" &&
            (string?)Field(after, "_upscaleModeSelect").Attribute("_value") == "NVIDIA DLSS 4.5",
            "预览未应用预期画质", "Preview omitted expected graphics changes");
        foreach (string key in new[] { "_languageOption", "_controlOption", "_cameraShake", "_values" })
            Check(XNode.DeepEquals(Field(before, key), Field(after, key)),
                "预览改动了无关设置 " + key, "Preview changed an unrelated setting " + key);

        var path = store.Commit(edit.Original, edit.Updated);
        var backup = store.List().Single();
        Check(store.Read().SequenceEqual(edit.Updated) && path == Path.Combine(store.Backups, backup.Id) &&
            File.ReadAllBytes(path).SequenceEqual(original) && store.ReadBackup(backup.Id).SequenceEqual(original),
            "应用或整份备份不一致", "Applied settings or full backup differ from expected bytes");
        var repeat = new GameGraphics(store.Read(), platform).Plan(advice, card);
        Check(repeat.Settings.All(f => f.Before == f.After) && repeat.Updated.SequenceEqual(edit.Updated) &&
            store.Commit(repeat.Original, repeat.Updated) == null && store.List().Length == 1,
            "重复应用产生了修改或备份", "Reapplying unchanged settings produced changes or a backup");

        Reject<IOException>(() => store.Commit(original, edit.Updated), "未拒绝过期基线", "Stale baseline accepted");
        Check(store.Read().SequenceEqual(edit.Updated) && store.List().Length == 1,
            "冲突写入改变了文件或备份", "Conflicting write changed settings or backups");
        var restore = store.ReadBackup(backup.Id);
        _ = new GameGraphics(restore, platform);
        var previous = store.Commit(edit.Updated, restore);
        Check(store.Read().SequenceEqual(original) && previous != null && File.ReadAllBytes(previous).SequenceEqual(edit.Updated) &&
            store.List().Length == 2, "恢复未保留完整设置", "Restore failed to preserve both versions");

        File.WriteAllBytes(path!, edit.Updated);
        Reject<IOException>(() => store.ReadBackup(backup.Id), "接受了被篡改的备份", "Tampered backup accepted");
        foreach (string invalid in new[] { xml.Replace("Version=\"9\"", "Version=\"10\""),
            xml.Replace("OS_M_Windows", "OS_M_Unknown"), xml.Replace("OptionBool Name=\"_enableRaytracing", "OptionFloat Name=\"_enableRaytracing") })
            Reject<InvalidDataException>(() => new GameGraphics(Encoding.UTF8.GetBytes(invalid), platform).Plan(advice, card),
                "接受了未知画质格式", "Unsupported graphics format accepted");
        Check(store.Read().SequenceEqual(original) && store.List().Length == 2,
            "拒绝操作后设置或备份发生变化", "Rejected operations changed settings or backup count");
    }

    static void TestInstaller(string root, VideoCard card)
    {
        string bin = Directory.CreateDirectory(Path.Combine(root, "game", "bin64")).FullName;
        string exe = Path.Combine(bin, "CrimsonDesert.exe");
        File.WriteAllText(exe, "test");
        var installer = new DlssInstaller(root, Path.Combine(root, "local"));
        DlssInstaller.Plan Inspect(int driver = 61500, bool native = true, string? folder = null) =>
            installer.InspectAt(bin, card with { Driver = driver }, native, folder);
        var plan = Inspect();
        Check(plan.Ready && !plan.Installed && !plan.Removable && plan.Conflicts.Length == 0 &&
            Inspect(61499) is { Ready: false, Conflicts.Length: > 0 } && !Inspect(native: false).Ready,
            "驱动门槛或原生 DLSS 检查异常", "Unexpected driver threshold or native DLSS check");
        string[] conflicts = ["d3d12.dll", "other.addon64", DlssPackage.ReShade.FileName];
        foreach (string name in conflicts) File.WriteAllText(Path.Combine(bin, name), "test");
        var blocked = Inspect();
        Check(!blocked.Ready && conflicts.All(name => blocked.Conflicts.Contains(name)) &&
            blocked.Files.Single(f => f.Name == DlssPackage.ReShade.FileName).Source == "conflict",
            "漏报组件冲突", "Component conflict missed");
        foreach (string name in conflicts) File.Delete(Path.Combine(bin, name));

        var part = DlssPackage.ReShade;
        string folder = Directory.CreateDirectory(Path.Combine(root, "source")).FullName;
        string fake = Path.Combine(folder, part.EntryName);
        using (var file = File.Create(fake)) file.SetLength(part.Length);
        var inspected = Inspect(folder: folder);
        Check(inspected.Files.Single(f => f.Name == part.FileName) is { Source: "download", LocalFile: null } &&
            inspected.Warnings.Any(w => w.Contains(part.EntryName)),
            "未排除同长度的伪造来源", "Same-length forged source was not rejected");

        // 仅用本地假文件，跳过其他组件。 Keep every staging path offline.
        var local = plan with { Files = plan.Files.Select(f => f with {
            Source = f.Name == part.FileName ? "local" : "present", LocalFile = fake }).ToArray() };
        var progress = new Progress<DlssInstaller.Notice>();
        void Clean() => Check(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToHashSet().SetEquals([exe, fake]) &&
            File.ReadAllText(exe) == "test", "失败或取消后有残留文件", "Failure or cancellation left files behind");
        Reject<InvalidDataException>(() => installer.Install(local, progress, CancellationToken.None).GetAwaiter().GetResult(),
            "暂存接受了错误摘要", "Staging accepted a digest mismatch");
        Clean();
        // 跳过暂存，直接触发发布前的取消检查。 Reach the pre-publication cancellation check without staging.
        var cancelled = local with { Files = local.Files.Select(f => f with { Source = "present" }).ToArray() };
        Reject<OperationCanceledException>(() => installer.Install(cancelled, progress, new CancellationToken(true)).GetAwaiter().GetResult(),
            "未响应取消", "Cancellation was ignored");
        Clean();
    }
}
