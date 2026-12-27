using System.Diagnostics;
using System.Text.Json;
using CDSE.Core.Saves;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Pywel;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Language.Load();
        try
        {
            DirectoryInfo? root = new(AppContext.BaseDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "ui", "index.html"))) root = root.Parent;
            if (root == null) throw new FileNotFoundException(Lang.Pick("找不到 ui 文件夹。请将程序与界面和数据文件放在一起。", "The ui folder is missing. Keep the executable, interface and data folders together."));
            using var iconData = typeof(Program).Assembly.GetManifestResourceStream("Pywel.App.ico")
                ?? throw new InvalidDataException("Missing Pywel.App.ico");
            using var appIcon = new Icon(iconData, SystemInformation.IconSize);
            var home = root.FullName;
            string? path = args.FirstOrDefault();
            string? requestedGame = null;
            while (true)
            {
                if ((requestedGame != null || !LocalAssets.Ready(home)) &&
                    !PrepareLocalFiles(home, appIcon, requestedGame)) return;
                bool available = LocalAssets.Installed(home)!.HasDlc;
                bool dlc = LocalAssets.UseDlc(home, available);
                DlcContent.Hidden = !dlc;
                using var window = new EditorWindow(home, path, dlc, available) { Icon = appIcon };
                Application.Run(window);
                if (!window.Restart) break;
                path = window.Reopen;
                requestedGame = window.RequestedGame;
            }
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, Lang.Pick("红色沙漠 · 存档编辑器", "Crimson Desert · Save Editor"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    static bool PrepareLocalFiles(string home, Icon appIcon, string? requested)
    {
        if (!LocalAssets.HasGenerator(home))
            throw new FileNotFoundException(Lang.Pick("缺少本地游戏数据。请完整解压 Windows 发行包，使用源码时请先执行 prepare.ps1。", "Local game data is missing. Extract the entire Windows package, or run prepare.ps1 when building from source."));
        var game = requested ?? LocalAssets.Installed(home)?.game;
        bool automatic = true;
        while (true)
        {
            game ??= GameFolderDialog.Choose(null, appIcon, null, automatic);
            if (game == null) return LocalAssets.Ready(home);
            if (GameLocator.Same(game, LocalAssets.Installed(home)?.game) && LocalAssets.Ready(home)) return true;
            try { Generate(home, appIcon, game); return true; }
            catch (Exception ex)
            {
                var retry = MessageBox.Show(Lang.Pick(
                    "准备本地资源失败。请检查游戏文件和目录写入权限，点击“重试”重新选择安装目录。",
                    "Could not prepare local data. Check game files and folder permissions. Choose Retry to select a folder.") +
                    "\n\n" + game + "\n\n" + ex.Message, "Pywel", MessageBoxButtons.RetryCancel, MessageBoxIcon.Error);
                if (retry != DialogResult.Retry) return LocalAssets.Ready(home);
                game = null;
                automatic = false;
            }
        }
    }

    static void Generate(string home, Icon appIcon, string game)
    {
        using var progress = new Form
        {
            Icon = appIcon,
            Text = Lang.Pick("Pywel · 准备本地资源", "Pywel · Preparing local data"), StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog, ControlBox = false, ClientSize = new Size(552, 152)
        };
        var status = new Label { Left = 22, Top = 18, Width = 508, Height = 26 };
        progress.Controls.Add(status);
        progress.Controls.Add(new Label { Left = 22, Top = 47, Width = 508, Height = 23, Text = game, AutoEllipsis = true, UseMnemonic = false });
        progress.Controls.Add(new ProgressBar { Left = 22, Top = 79, Width = 508, Height = 14, Style = ProgressBarStyle.Marquee });
        progress.Controls.Add(new Label { Left = 22, Top = 109, Width = 508, Height = 36, Text = Lang.Pick("这可能需要几分钟。完成后将自动打开编辑器。", "This may take a few minutes. The editor will open automatically.") });
        Exception? error = null;
        progress.Shown += async (_, _) =>
        {
            try
            {
                await LocalAssets.Build(home, game, text => status.Text = text);
                string exe = Path.Combine(game, "bin64", "CrimsonDesert.exe");
                if (File.Exists(exe))
                {
                    try
                    {
                        using var icon = Icon.ExtractAssociatedIcon(exe);
                        if (icon != null)
                        {
                            using var output = File.Create(Path.Combine(home, "ui", "CrimsonDesert.ico"));
                            icon.Save(output);
                        }
                    }
                    catch (Exception) { /* The built-in emblem is also usable. */ }
                }
            }
            catch (Exception ex) { error = ex; }
            finally { progress.Close(); }
        };
        progress.ShowDialog();
        if (error != null) throw new InvalidOperationException(error.Message, error);
    }
}

internal sealed partial class EditorWindow : Form
{
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int bytes);
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1, caption = 0x001c1a18;
        DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
        DwmSetWindowAttribute(Handle, 35, ref caption, sizeof(int));
    }
    const string AppUrl = "https://pywel.local/index.html";
    readonly Session session;
    readonly PerformanceService performance;
    readonly DlssInstaller dlss;
    CancellationTokenSource? dlssJob;
    readonly WebView2 view;
    readonly string home;
    readonly string assets;
    public bool Restart { get; private set; }
    public string? Reopen { get; private set; }
    public string? RequestedGame { get; private set; }
    readonly string? initialPath;
    readonly SemaphoreSlim gate = new(1);
    string[] paths = [];
    bool hasFogPreview;
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public EditorWindow(string home,string? initialPath, bool dlc, bool available)
    {
        this.home = home;
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        performance=new(home,local);
        dlss=new(home,local);
        this.initialPath=initialPath;
        assets = LocalAssets.Root(home, dlc);
        session = new(assets, backupHome: home, dlcAvailable: available);
        Text = Language.Title;
        MinimumSize = new Size(980, 650);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1440, 880);
        if (Screen.PrimaryScreen is { } screen && (screen.WorkingArea.Width < 1460 || screen.WorkingArea.Height < 940))
            WindowState = FormWindowState.Maximized;
        BackColor=Color.FromArgb(21,24,26);

        view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
        Controls.Add(view);
        Shown += Start;
        FormClosed += (_,_)=>modManager?.Dispose();
        FormClosing += (_,e) =>
        {
            if (gate.CurrentCount==0) { e.Cancel=true; return; }
            if ((hasFogPreview || session.Active?.Dirty==true) &&
                !Confirm(hasFogPreview ? Lang.Pick("迷雾预览还未应用。确定放弃预览和所有未写入的修改并退出吗？", "Discard the fog preview and all unsaved edits, then exit?") : Lang.Pick("还有未写入的修改，确定放弃并退出吗？", "Discard all unsaved edits and exit?"))) e.Cancel=true;
        };
    }
    bool Confirm(string text) => MessageBox.Show(this,text,Lang.Pick("红色沙漠 · 存档编辑器", "Crimson Desert · Save Editor"), MessageBoxButtons.YesNo,
        MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;

    async void Start(object? sender, EventArgs e)
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null,Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PywelEditor","WebView"));
            await view.EnsureCoreWebView2Async(env);
            var core = view.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled=false;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.AreBrowserAcceleratorKeysEnabled=false;
            core.Settings.IsZoomControlEnabled=false;
            core.Settings.IsStatusBarEnabled=false;
            core.Settings.IsSwipeNavigationEnabled=false;
            core.Settings.AreHostObjectsAllowed=false;
            core.SetVirtualHostNameToFolderMapping("pywel.local",Path.Combine(home,"ui"),CoreWebView2HostResourceAccessKind.DenyCors);
            foreach (var part in new[] { "catalog","world" })
                core.SetVirtualHostNameToFolderMapping(part+".pywel.local",Path.Combine(assets,part),CoreWebView2HostResourceAccessKind.Allow);
            core.NavigationStarting += (_,a)=>a.Cancel=a.Uri!=AppUrl;
            core.NewWindowRequested += (_,a)=>a.Handled=true;
            core.WebMessageReceived += Receive;
            await core.AddScriptToExecuteOnDocumentCreatedAsync($"globalThis.pywelLanguage = '{Language.Current}'");
            core.Navigate(AppUrl);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,Lang.Pick("无法启动编辑界面，请检查 Microsoft Edge WebView2 运行时。\n", "Could not start the interface. Check the Microsoft Edge WebView2 Runtime.\n")+ex.Message);
            Close();
        }
    }

    async void Receive(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (e.Source!=AppUrl) return;
        var message = e.WebMessageAsJson;
        // Cancellation must not queue behind the download it is meant to stop.
        if(message=="\"cancelDlss\""){dlssJob?.Cancel();return;}
        using var request=JsonDocument.Parse(message);
        var a=request.RootElement;
        if(a.ValueKind!=JsonValueKind.Object)return;
        if(a.TryGetProperty("cancelModJob",out var cancel))
        {
            if(cancel.ValueKind==JsonValueKind.Number && cancel.TryGetInt32(out int job))modJobs.GetValueOrDefault(job)?.Cancel();
            return;
        }
        if(!a.TryGetProperty("id",out var number)||number.ValueKind!=JsonValueKind.Number||!number.TryGetInt32(out int id)||
           !a.TryGetProperty("op",out var operation)||operation.ValueKind!=JsonValueKind.String)return;
        string op=operation.GetString()!;
        using var mod=op.StartsWith("mods",StringComparison.Ordinal)?new CancellationTokenSource():null;
        if(mod!=null && !modJobs.TryAdd(id,mod))return;
        await gate.WaitAsync();
        // Leave WebView2's event callback before showing any modal Windows dialogs.
        await Task.Yield();
        try
        {
            if(mod?.IsCancellationRequested==true)throw new IOException(Lang.Pick("操作已取消。","Operation cancelled."));
            var reply = await Route(op,a);
            var json = await Task.Run(()=>JsonSerializer.Serialize(new { id, reply }, Json));
            if (!IsDisposed) view.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch (Exception error)
        {
            if (!IsDisposed) view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new {id,error=Explain(error)}));
        }
        finally
        {
            if(mod!=null)modJobs.Remove(id);
            gate.Release();
            if (Restart && !IsDisposed) BeginInvoke(Close);
        }
    }

    static string Explain(Exception ex) => ex.Message switch
    {
        "The bag does not have enough empty slots." => Lang.Pick("背包空位不足，请减少数量或先清理背包。", "Not enough inventory space. Reduce the quantity or free up slots."),
        "Personal storage does not have enough empty slots." => Lang.Pick("个人仓库空位不足，请减少数量或先清理仓库。", "Not enough personal storage space. Reduce the quantity or free up slots."),
        "Personal storage is unavailable." => Lang.Pick("此存档尚无可用的个人仓库。可在「仓储」页面登记。", "Register Personal Storage under Storage before adding items here."),
        "Quantity must be 1–999,999,999." => Lang.Pick("物品总数须在 1 到 999,999,999 之间。", "Quantity must be between 1 and 999,999,999."),
        "This item cannot be added." => Lang.Pick("这个物品不支持直接添加。", "This item cannot be added directly."),
        "DLC content cannot be added to a game without the DLC installed." => Lang.Pick("请先切换到「未知征途」模式。", "Switch to Charting the Unknown mode first."),
        "SAVE HMAC verification failed." => Lang.Pick("存档签名不匹配，可能已损坏或不是受支持的版本。", "Save signature mismatch. The file may be damaged or unsupported."),
        "This item cannot be more than one here." => Lang.Pick("此位置的物品数量不能超过 1。", "The quantity here cannot exceed one."),
        "Remove Abyss Gear before locking its socket." => Lang.Pick("请先移除对应孔位的阿比斯齿轮。", "Remove the Abyss Gear before closing the socket."),
        "This Abyss Gear does not fit this equipment." => Lang.Pick("这个阿比斯齿轮与当前装备不匹配。", "This Abyss Gear is incompatible with the selected equipment."),
        "Not a complete SAVE container." => Lang.Pick("文件不是完整的游戏存档，请选择 save.save。", "Select a complete save.save file."),
        _ => ex.Message
    };

    async Task<object?> Route(string op, JsonElement arg)
    {
        if(op.StartsWith("mods",StringComparison.Ordinal))return await RouteMods(op,arg);
        switch (op)
        {
            case "checkDlss":
                string? dlssFolder=null;
                if(arg.GetProperty("selectFolder").GetBoolean())
                {
                    using var picker=new FolderBrowserDialog {
                        Description=Lang.Pick("选择已解压的 DLSS 5 组件文件夹","Select the extracted DLSS 5 component folder"),
                        UseDescriptionForTitle=true,ShowNewFolderButton=false
                    };
                    if(picker.ShowDialog(this)!=DialogResult.OK)return null;
                    dlssFolder=picker.SelectedPath;
                }
                return await Task.Run(()=>dlss.Inspect(arg.Int("adapter"),dlssFolder));
            case "installDlss":
            case "removeDlss":
                var notify=new Progress<DlssInstaller.Notice>(item=>{
                    if(!IsDisposed&&view.CoreWebView2!=null)
                        view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new {dlssProgress=item},Json));
                });
                using(var action=new CancellationTokenSource(TimeSpan.FromMinutes(10)))
                {
                    dlssJob=action;
                    try
                    {
                        await Task.Run(()=>dlss.Finish(arg.Str("ticket"),op=="removeDlss",notify,action.Token));
                        return true;
                    }
                    catch(OperationCanceledException)
                    {
                        throw new IOException(Lang.Pick("操作已取消或下载超时。","Cancelled or the download timed out."));
                    }
                    finally{dlssJob=null;}
                }
            case "performance":
                return await Task.Run(()=>performance.Preview(arg));
            case "applyPerformance":
                return await Task.Run(()=>performance.Commit(arg.Str("ticket"),null));
            case "restorePerformance":
                return await Task.Run(()=>performance.Commit(arg.Str("ticket"),arg.Str("backup")));
            case "rewardGuard":
                return RewardGuard.Inspect(home);
            case "installRewardGuard":
                var guard = RewardGuard.Inspect(home);
                if (guard.installed || guard.needsLoader != arg.GetProperty("loader").GetBoolean() ||
                    !guard.bin.Equals(arg.GetProperty("bin").GetString(), StringComparison.OrdinalIgnoreCase)) return guard;
                return await RewardGuard.Install(guard);
            case "findGameFolder":
                if (hasFogPreview || session.Active?.Dirty == true)
                    throw new InvalidOperationException(Lang.Pick("请先结束迷雾预览，并保存或撤销修改。", "Finish the fog preview and save or undo changes first."));
                if (!LocalAssets.HasGenerator(home))
                    throw new InvalidOperationException(Lang.Pick("源码版本请运行 prepare.ps1 重新生成资源。", "For a source build, run prepare.ps1 to rebuild local data."));
                string? current = LocalAssets.RecordedGame(home);
                var selected = GameFolderDialog.Choose(this, Icon!, current, false);
                if (selected == null) return false;
                if (GameLocator.Same(selected, current) && LocalAssets.Ready(home)) return false;
                Reopen = session.Active?.FileName;
                RequestedGame = selected;
                Restart = true;
                return true;
            case "setContentMode":
                if (hasFogPreview || session.Active?.Dirty == true)
                    throw new InvalidOperationException(Lang.Pick("请先退出迷雾预览并保存当前修改。", "Finish the fog preview and save your changes before switching."));
                LocalAssets.Select(home, arg.GetProperty("dlc").GetBoolean());
                Reopen = session.Active?.FileName;
                Restart = true;
                return true;
            case "setLanguage":
                Language.Select(arg.Str("value"));
                Text = Language.Title;
                return Language.Current;
            case "fogPreview":
                hasFogPreview = arg.GetProperty("active").GetBoolean();
                return null;
            case "init":
                paths = Slot.Find();
                var path = initialPath != null && File.Exists(initialPath) ? initialPath : paths.FirstOrDefault();
                return path == null ? null : await Task.Run(()=>session.Open(path));
            case "slots":
                paths=Slot.Find();
                return await Task.Run(()=>paths.Select(Slot.Describe).ToArray());
            case "open":
                return await Task.Run(()=>session.Open(paths[arg.Int("index")]));
            case "choose":
                using (var file = new OpenFileDialog { Title=Lang.Pick("选择主存档 save.save", "Select the main save.save file"),Filter=Lang.Pick("游戏存档 (*.save)|*.save|所有文件|*.*", "Game saves (*.save)|*.save|All files|*.*") })
                {
                    if (file.ShowDialog(this)!=DialogResult.OK) return null;
                    return await Task.Run(()=>session.Open(file.FileName));
                }
            case "importHouseFile":
                using (var file = new OpenFileDialog { Title=Lang.Pick("选择自建房布局","Choose a house layout"), Filter="House layout|*.cdse;*.layout;*.shpack;*.json|All files|*.*" })
                {
                    if(file.ShowDialog(this)!=DialogResult.OK) return null;
                    return await Task.Run(()=>HomeEditor.Inspect(file.FileName));
                }
            case "exportHouseFile":
                using (var file = new SaveFileDialog { Title=Lang.Pick("导出自建房布局","Export house layout"), FileName=$"Pywel-{arg.Key("plot")}.cdse", DefaultExt="cdse", Filter="House layout|*.cdse" })
                {
                    if(file.ShowDialog(this)!=DialogResult.OK)return false;
                    await Task.Run(()=>HomeEditor.Export(session.Active!.Main,arg.Key("plot"),file.FileName));
                    return true;
                }
            case "export":
                using (var folder = new FolderBrowserDialog { Description=Lang.Pick("选择导出位置，将自动新建独立存档文件夹", "Select a destination. The editor will create a new folder for the copy."),UseDescriptionForTitle=true,InitialDirectory=home })
                {
                    if (folder.ShowDialog(this)!=DialogResult.OK) return null;
                    return await Task.Run(()=>session.Export(folder.SelectedPath));
                }
            case "saveToNewSlot":
                return await Task.Run(()=>session.SaveToNewSlot(arg));
            case "backupWrite":
                if(hasFogPreview)throw new InvalidOperationException(Lang.Pick("请先结束迷雾预览。","Finish the fog preview first."));
                return await Task.Run(()=>session.Read(op,arg));
            case "showFolder":
                if (session.LastFolder is { } dir && Directory.Exists(dir))
                    Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
                return null;
            case "commit":
            case "restore":
                if (arg.Int("revision")!=session.Revision) throw new InvalidOperationException(Lang.Pick("存档已更新，请检查最新修改。", "The save has changed. Review the latest edits."));
                string? backup=op=="restore"?arg.Str("backup"):null;
                if (backup!=null && hasFogPreview)throw new InvalidOperationException(Lang.Pick("请先结束迷雾预览。","Finish the fog preview first."));
                if (!Confirm((backup==null?Lang.Pick("将修改写入以下存档吗？", "Write your changes to this save?"):Lang.Pick("将选中的备份恢复到原文件吗？", "Restore the selected backup to the original file?"))+
                    "\n\n"+session.Active!.FileName+Lang.Pick("\n\n写入前会备份当前文件。请确保游戏已经退出。", "\n\nA backup will be made before writing. Make sure the game has closed."))) return null;
                return await Task.Run(()=>session.Commit(backup));
            case "change":
                return await Task.Run(()=>session.Change(arg.Str("command"),arg));
            default:
                return await Task.Run(()=>session.Read(op,arg));
        }
    }
}
