using System.Text.Json;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed class PerformanceService(string home,string local)
{
    readonly GraphicsStore store=new(local);
    record Pending(string Ticket,GameGraphics.Edit Edit,LocalAssets.Profile Installation,DisplayHardware Hardware,VideoCard Selected);
    Pending? pending;
    internal static LocalAssets.Profile Game(string home)=>LocalAssets.Installed(home)??throw new IOException(
        Pick("请重新指定游戏安装目录。","Select the game installation again."));

    public async Task<object> Preview(JsonElement arg)
    {
        pending=null;
        var installed=Game(home);
        string bin=Path.Combine(installed.game,"bin64");
        var hw=DisplayProbe.Detect(bin);
        int requested=arg.Int("adapter");
        var card=hw.Cards.FirstOrDefault(c=>c.Index==(requested<0?hw.Preferred:requested))??
            throw new ArgumentException(Pick("显卡已切换，请重新检测。","The GPU changed. Detect hardware again."));
        var scores=await BenchmarkData.Get(hw,card,arg.GetProperty("online").GetBoolean()).ConfigureAwait(false);
        byte[]? platform=null;
        GameGraphics? graphics=null;
        GraphicsStore.Backup[] backups=[];
        string? error=null;
        try
        {
            platform=GameGraphics.Platform(installed.game);
            graphics=new(store.Read(),platform);
            backups=store.List();
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or System.Xml.XmlException or UnauthorizedAccessException or ArgumentException)
        {error=ex.Message;}
        int width=arg.Int("width"),height=arg.Int("height");
        string source="manual";
        if(width==0 && height==0)
        {
            var size=graphics?.GameSize();
            width=size?.Width??hw.Width;
            height=size?.Height??hw.Height;
            source=size==null?"monitor":"game";
            if(width<640||height<480){width=1920;height=1080;source="fallback";}
        }
        string goal=arg.Str("goal");
        var (advice,autoTarget,limits)=QualityAdvisor.Preview(hw,card,scores,width,height,source,goal,arg.Int("target"));
        if(graphics!=null&&error==null)
        {
            try
            {
                var edit=graphics.Plan(advice,card);
                // The selected profile must be stable when read again.
                var repeat=new GameGraphics(edit.Updated,platform!).Plan(advice,card);
                if(!repeat.Updated.SequenceEqual(edit.Updated))throw new InvalidDataException(Pick("画质预览复核失败。","Graphics verification failed."));
                pending=new(Guid.NewGuid().ToString("N"),edit,installed,hw,card);
            }
            catch(Exception ex) when(ex is InvalidDataException or System.Xml.XmlException or ArgumentException or KeyNotFoundException)
            {error=ex.Message;}
        }
        return new {hardware=hw,selected=card.Index,scores,advice,autoTarget,limits,error,settings=pending?.Edit.Settings??[],
            ticket=pending?.Ticket,backups,canApply=pending is {} p && !p.Edit.Original.SequenceEqual(p.Edit.Updated),
            config=store.PathName,running=GameGuard.Running(store.PathName)};
    }

    public object Commit(string ticket,string? backup)
    {
        var p=pending;
        pending=null;
        if(p==null||p.Ticket!=ticket||Game(home)!=p.Installation)throw new InvalidOperationException(
            Pick("请先重新生成画质预览。","Refresh the graphics preview first."));
        byte[] replacement;
        if(backup==null)
        {
            var hw=DisplayProbe.Detect(Path.Combine(p.Installation.game,"bin64"));
            if(!hw.Cards.Contains(p.Selected)||hw.Cpu!=p.Hardware.Cpu||hw.Scheduling!=p.Hardware.Scheduling||
               hw.Width!=p.Hardware.Width||hw.Height!=p.Hardware.Height||hw.Hertz!=p.Hardware.Hertz||hw.Dlss!=p.Hardware.Dlss||
               hw.FrameGeneration!=p.Hardware.FrameGeneration||hw.RayReconstruction!=p.Hardware.RayReconstruction)
                throw new IOException(Pick("硬件或显示模式已变化，请重新检测。","The hardware or display mode changed. Detect again."));
            replacement=p.Edit.Updated;
        }
        else
        {
            replacement=store.ReadBackup(backup);
            _=new GameGraphics(replacement,GameGraphics.Platform(p.Installation.game));
        }
        return new {backup=store.Commit(p.Edit.Original,replacement)};
    }
}
