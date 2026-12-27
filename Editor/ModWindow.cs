using System.Diagnostics;
using System.Text.Json;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class EditorWindow
{
    ModManager? modManager;
    NexusClient.KeyMemory? savedNexus;
    readonly Dictionary<int,CancellationTokenSource> modJobs=[];

    // A signed NXM URL belongs to one download. Do not pass it to the editor WebView.
    string? RequestNxm()
    {
        using var form=new Form {
            Text=Pick("Nexus · 临时下载链接","Nexus · Temporary download link"),
            ClientSize=new(520,190), StartPosition=FormStartPosition.CenterParent,
            FormBorderStyle=FormBorderStyle.FixedDialog, MinimizeBox=false, MaximizeBox=false, ShowInTaskbar=false,
            AutoScaleMode=AutoScaleMode.Dpi, AutoScaleDimensions=new SizeF(96,96),
            Font=new Font("Microsoft YaHei UI",10), Icon=Icon, BackColor=Color.FromArgb(28,31,33), ForeColor=Color.WhiteSmoke
        };
        string label=Pick("粘贴 Nexus 为所选文件签发的 nxm:// 链接。该链接仅用于本次下载。",
            "Paste the signed nxm:// link for this file. It will only be used for this download.");
        var field=new TextBox {
            Location=new(22,82),Width=476,UseSystemPasswordChar=true,MaxLength=4096,TabIndex=0,
            AccessibleName="NXM"
        };
        Button ButtonFor(string name,DialogResult result,int x,int order) => new() {
            Text=name,Size=new Size(114,34),Location=new Point(x,132),TabIndex=order, DialogResult=result,
            BackColor=result==DialogResult.OK ? Color.FromArgb(212,176,117) : Color.FromArgb(60,63,65),
            ForeColor=result==DialogResult.OK?Color.Black:Color.White,FlatStyle=FlatStyle.Flat
        };
        var ok=ButtonFor(Pick("下载","Download"),DialogResult.OK,384,1);
        var cancel=ButtonFor(Pick("取消","Cancel"),DialogResult.Cancel,260,2);
        form.Controls.AddRange([new Label{Text=label,Location=new(22,18),Size=new(476,62)},field,cancel,ok]);
        form.AcceptButton=ok;
        form.CancelButton=cancel;
        form.ActiveControl=field;
        ok.Enabled=false;
        field.TextChanged+=(_,_)=>ok.Enabled=field.TextLength>0;
        var secret=form.ShowDialog(this)==DialogResult.OK?field.Text.Trim():null;
        field.Clear();
        return secret;
    }

    async Task<object?> RouteMods(string op,JsonElement arg)
    {
        var manager=modManager??=new(home,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        bool interactive=op switch
        {
            "modsDetail"=>Option(arg,"interactive"),
            "modsUpdates"=>Option(arg,"download"),
            "modsWebsite" or "modsFiles" or "modsDownload" or "modsLinkMatches" or "modsBind" or "modsImport" or "modsRestore"=>true,
            "modsToggle"=>!Option(arg,"disable"),
            _=>false
        };
        // Routes run under the editor's queue. Background previews and list refreshes
        // are intentionally unable to raise a prompt or grant consent.
        manager.Nexus.AdultPrompt=interactive?AskAdult:null;
        try { return await RouteModAction(manager,op,arg); }
        catch(NexusClient.AdultNotConfirmed){return null;}
        finally { manager.Nexus.AdultPrompt=null; }
    }

    static bool Option(JsonElement arg,string name)=>
        arg.TryGetProperty(name,out var value)&&value.ValueKind==JsonValueKind.True;

    Task<(bool Accepted,bool Remember)> AskAdult(int id,CancellationToken ct) =>
        InvokeAsync(()=>{
            ct.ThrowIfCancellationRequested();
            return NexusAdultDialog.Ask(this,id);
        },ct);

    async Task<object?> RouteModAction(ModManager manager,string op,JsonElement arg)
    {
        var memory=savedNexus??=new(manager.Nexus,new NexusCredentialStore());
        object Status(ModReport scan)=>new{
            scan=manager.ForDisplay(scan),backup=manager.HasBackup,rememberAdult=manager.Nexus.RememberAdult,
            keySaved=memory.Saved,keyUnreadable=memory.Unreadable,keyNotice=memory.TakeNotice()
        };
        bool Flag(string key)=>arg.GetProperty(key).GetBoolean();
        string? file=null,secret=null;
        var action=modJobs[arg.Int("id")];
        if(op=="modsBrowserProxy")return BrowserProxyDialog.Edit(this);
        if(op is "modsLogin" or "modsConnect")
        {
            var ct=modJobs[arg.Int("id")].Token;
            var login=NexusLoginDialog.ShowSignIn(this,manager.Nexus,memory.Saved,ct);
            if(login is not { } choice)return null;
            // Only publish the verified user after the native window has returned
            // successfully and the library can be displayed. No browser data is sent.
            return await Task.Run(()=>{
                var state=manager.Inspect();
                var account=memory.Accept(choice.Login,choice.Remember,ct);
                manager.DiscardSelections();
                return Status(state with {Account=account});
            },ct);
        }
        if(op=="modsTranslate")
        {
            var parts=manager.Nexus.TranslationFor(arg.Int("modId"));
            NexusTranslationDialog.ShowTranslation(this,parts,action.Token);
            return true;
        }
        if(op=="modsWebsite")
        {
            int id=arg.Int("modId");
            if(id<0)throw new ArgumentException();
            if(id>0)await manager.Nexus.AllowedDetail(id,action.Token);
            var address=id==0? NexusClient.KeysPage:NexusClient.Page(id);
            if(id>0&&arg.TryGetProperty("overview",out var overview)&&overview.ValueKind==JsonValueKind.True)address=address.Split('?')[0];
            Process.Start(new ProcessStartInfo(address){UseShellExecute=true});
            return true;
        }
        if(op=="modsDownload" && !await manager.Nexus.ConfirmKnownAdult(arg.Int("modId"),action.Token))return null;
        if((op=="modsImport"||op=="modsToggle"&&!Option(arg,"disable"))&&arg.Str("key") is {Length:>0} target)
        {
            var item=(await Task.Run(manager.Inspect,action.Token)).Items.FirstOrDefault(m=>m.Key==target);
            if(item?.NexusId>0 && !await manager.Nexus.ConfirmKnownAdult(item.NexusId,action.Token))return null;
        }
        if(op is "modsDmm" or "modsImport")
        {
            using var picker=new OpenFileDialog {
                Filter=op=="modsDmm"?"Definitive Mod Manager|DMM.exe":
                    Pick("MOD 文件","Mod files")+"|*.zip;*.7z;*.rar;*.asi",
                CheckFileExists=true,RestoreDirectory=true,Multiselect=false,
                Title=op=="modsDmm"?Pick("选择 DMM.exe","Select DMM.exe"):Pick("选择本地 MOD","Choose a local mod")
            };
            if(picker.ShowDialog(this)!=DialogResult.OK)return null;
            file=picker.FileName;
        }
        if(op=="modsDownload" && Flag("useNxm"))
        {
            secret=RequestNxm();
            if(string.IsNullOrEmpty(secret))return null;
        }
        int requestId=arg.Int("id");
        IProgress<ModManager.Progress> progress=new Progress<ModManager.Progress>(item=>{
            try
            {
                if(!IsDisposed && view.CoreWebView2!=null)
                    view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new{modProgress=item,requestId},Json));
            }
            catch(Exception e){Trace.TraceWarning("Progress display failed: {0}",e.GetType().Name);}
        });
        void Report(ModManager.Progress item)
        {
            try { progress.Report(item); }
            catch(Exception e){Trace.TraceWarning("Progress dispatch failed: {0}",e.GetType().Name);}
        }
        // Large transfers use a per-stream idle timeout. The user may still cancel the entire job.
        bool downloading=op is "modsDownload" or "modsLoader" || op=="modsUpdates"&&Flag("download");
        if(!downloading)action.CancelAfter(TimeSpan.FromMinutes(25));
        try
        {
            return await Task.Run<object?>(async ()=>
            {
                var ct=action.Token;
                switch(op)
                {
                    case "modsScan":
                        var scanned=manager.Inspect();
                        memory.CheckSaved();
                        return Status(scanned);
                    case "modsAutoLogin":
                        var state=manager.Inspect();
                        var account=await memory.Reconnect(ct);
                        if(account!=null&&state.Account==null)manager.DiscardSelections();
                        return Status(state with{Account=account});
                    case "modsRemember":
                        var current=manager.Inspect();
                        memory.Remember(Flag("remember"),ct);
                        return Status(current);
                    case "modsResetAdult":
                        manager.RestoreAdultWarning();
                        return Status(manager.Inspect());
                    case "modsDmm":case "modsDmmAuto":return Status(manager.SetDmm(file));
                    case "modsDisconnect":
                        manager.Nexus.Forget();
                        manager.DiscardSelections();
                        return Status(manager.Inspect());
                    case "modsSearch":return await manager.Nexus.Catalog(arg.Str("query"),arg.Str("sort"),
                        arg.Str("direction") is "asc"?"asc":"desc",arg.Str("category"),arg.Int("page"),
                        Option(arg,"refresh"),ct,Option(arg,"expand"),
                        (loaded,total)=>Report(new(Pick("读取 Nexus 目录","Reading the Nexus catalog"),loaded,total,Mode:"catalog")));
                    case "modsDetail":return await manager.Nexus.Detail(arg.Int("modId"),ct);
                    case "modsCover":return await manager.Nexus.Cover(arg.Int("modId"),arg.Int("index"),ct);
                    case "modsMatches":return await manager.Matches(arg.Str("key"),ct,Report);
                    case "modsLinkMatches":
                        var selections=arg.GetProperty("choices").Deserialize<ModManager.Selection[]>(Json)??[];
                        return Status(await manager.LinkMatches(arg.Str("ticket"),selections,ct));
                    case "modsFiles":return await manager.Files(arg.Int("modId"),arg.Str("group"),ct,arg.Str("key"));
                    case "modsDownload":
                        return await manager.PrepareFile(arg.Int("modId"),arg.Str("group"),arg.GetProperty("fileId").GetInt64(),
                            secret,arg.Str("key"),ct,Report);
                    case "modsBind":
                        var input=arg.Str("source").Trim();
                        int id=NexusClient.ParseId(input);
                        if(id==0 && input!="")throw new ArgumentException(Pick("请输入有效的 Nexus 编号或本游戏的 MOD 链接。","Enter a valid Nexus ID or Crimson Desert mod link."));
                        return Status(await manager.Bind(arg.Str("key"),id,ct));
                    case "modsImport":return manager.Import(file!,arg.Str("key"),ct);
                    case "modsUpdates":return await manager.Updates(arg.Str("key"),Flag("download"),ct,Report);
                    case "modsLoader":return await manager.InstallLoader(ct,Report);
                    case "modsRestore":return await manager.ReviewRestore(ct);
                    case "modsCommit":return Status(manager.Commit(arg.Str("ticket")));
                    case "modsCancel":manager.CancelPlan();return true;
                    case "modsToggle":return Status(manager.Toggle(arg.Str("key"),Flag("disable"),arg.Str("digest")));
                    default:throw new ArgumentException(nameof(op));
                }
            });
        }
        catch(OperationCanceledException)
        {
            // Cancelling a read-only search or image must not discard another request's preview.
            if(downloading || op is "modsImport" or "modsRestore")manager.CancelPlan();
            if(downloading && !action.IsCancellationRequested)
                throw new IOException(Pick("下载长时间没有进度，请检查网络后重试。","Download stalled. Check your connection and retry."));
            throw new IOException(Pick("操作已取消或下载超时。","Operation cancelled or download timed out."));
        }
        catch(HttpRequestException)
        {
            throw new IOException(Pick("网络请求失败，请检查连接后重试。","Network request failed. Check your connection and try again."));
        }
        finally { secret=null; }
    }
}
