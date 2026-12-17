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
        try
        {
            DirectoryInfo? root = new(AppContext.BaseDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "ui", "index.html"))) root = root.Parent;
            if (root == null) throw new FileNotFoundException("找不到 ui 文件夹。请将程序与界面和数据文件放在一起。");
            if (!LocalAssets.Ready(root.FullName) && !PrepareLocalFiles(root.FullName)) return;
            DlcContent.Hidden = true;
            Application.Run(new EditorWindow(root.FullName,args.FirstOrDefault()));
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "红色沙漠 · 存档编辑器", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    static bool PrepareLocalFiles(string home)
    {
        if (!File.Exists(Path.Combine(home, "tools", "Catalog.exe")))
            throw new FileNotFoundException("缺少本地游戏数据。请完整解压 Windows 发行包，使用源码时请先执行 prepare.ps1。");
        using var picker = new FolderBrowserDialog
        {
            Description = "初次使用，请选择红色沙漠游戏安装目录（含 0008 和 bin64 的文件夹）。仅在本机读取游戏资源。",
            UseDescriptionForTitle = true, ShowNewFolderButton = false
        };
        while (true)
        {
            if (picker.ShowDialog() != DialogResult.OK) return false;
            if (File.Exists(Path.Combine(picker.SelectedPath, "0008", "0.pamt"))) break;
            MessageBox.Show("未找到 0008\\0.pamt，请选择游戏安装目录。", "Pywel");
        }
        using var progress = new Form
        {
            Text = "Pywel · 首次准备本地资源", StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog, ControlBox = false, ClientSize = new Size(464, 124)
        };
        var status = new Label { Left = 22, Top = 18, Width = 420, Height = 28 };
        progress.Controls.Add(status);
        progress.Controls.Add(new ProgressBar { Left = 22, Top = 51, Width = 420, Height = 14, Style = ProgressBarStyle.Marquee });
        progress.Controls.Add(new Label { Left = 22, Top = 81, Width = 420, Height = 30, Text = "这可能需要几分钟。完成后将自动打开编辑器。" });
        Exception? error = null;
        progress.Shown += async (_, _) =>
        {
            try
            {
                await LocalAssets.Build(home, picker.SelectedPath, text => status.Text = text);
                string exe = Path.Combine(picker.SelectedPath, "bin64", "CrimsonDesert.exe");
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
        if (error != null) throw new InvalidOperationException("本地资源生成失败，请检查游戏版本和目录写入权限。\n" + error.Message, error);
        return true;
    }
}

internal sealed class EditorWindow : Form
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
    readonly WebView2 view;
    readonly string home;
    readonly string? initialPath;
    readonly SemaphoreSlim gate = new(1);
    string[] paths = [];
    bool hasFogPreview;
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public EditorWindow(string home,string? initialPath)
    {
        this.home = home;
        this.initialPath=initialPath;
        session = new(home);
        Text = "红色沙漠  ·  存档编辑器     /     PYWEL";
        MinimumSize = new Size(980, 650);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1440, 880);
        if (Screen.PrimaryScreen is { } screen && (screen.WorkingArea.Width < 1460 || screen.WorkingArea.Height < 940))
            WindowState = FormWindowState.Maximized;
        BackColor=Color.FromArgb(21,24,26);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
        Controls.Add(view);
        Shown += Start;
        FormClosing += (_,e) =>
        {
            if (gate.CurrentCount==0) { e.Cancel=true; return; }
            if ((hasFogPreview || session.Active?.Dirty==true) &&
                !Confirm(hasFogPreview ? "迷雾预览还未应用。确定放弃预览和所有未写入的修改并退出吗？" : "还有未写入的修改，确定放弃并退出吗？")) e.Cancel=true;
        };
    }
    bool Confirm(string text) => MessageBox.Show(this,text,"红色沙漠 · 存档编辑器", MessageBoxButtons.YesNo,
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
                core.SetVirtualHostNameToFolderMapping(part+".pywel.local",Path.Combine(home,part),CoreWebView2HostResourceAccessKind.Allow);
            core.NavigationStarting += (_,a)=>a.Cancel=a.Uri!=AppUrl;
            core.NewWindowRequested += (_,a)=>a.Handled=true;
            core.WebMessageReceived += Receive;
            core.Navigate(AppUrl);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,"无法启动编辑界面，请检查 Microsoft Edge WebView2 运行时。\n"+ex.Message);
            Close();
        }
    }

    async void Receive(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (e.Source!=AppUrl) return;
        var message = e.WebMessageAsJson;
        await gate.WaitAsync();
        // Leave WebView2's event callback before showing any modal Windows dialogs.
        await Task.Yield();
        int id = 0;
        try
        {
            using var request = JsonDocument.Parse(message);
            var a = request.RootElement;
            id = a.Int("id");
            string op = a.Str("op");
            var reply = await Route(op,a);
            var json = await Task.Run(()=>JsonSerializer.Serialize(new { id, reply }, Json));
            if (!IsDisposed) view.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch (Exception error)
        {
            if (!IsDisposed) view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new {id,error=Explain(error)}));
        }
        finally { gate.Release(); }
    }

    static string Explain(Exception ex) => ex.Message switch
    {
        "The bag does not have enough empty slots." => "背包空位不足，请减少数量或先清理背包。",
        "Personal storage does not have enough empty slots." => "个人仓库空位不足，请减少数量或先清理仓库。",
        "Personal storage is unavailable." => "此存档尚无可用的个人仓库，请先在游戏中启用仓库并存档。",
        "Quantity must be 1–999,999,999." => "物品总数须在 1 到 999,999,999 之间。",
        "This item cannot be added." => "这个物品不支持直接添加。",
        "SAVE HMAC verification failed." => "存档签名不匹配，可能已损坏或不是受支持的版本。",
        "This item cannot be more than one here." => "此位置的物品数量不能超过 1。",
        "Remove Abyss Gear before locking its socket." => "请先移除对应孔位的阿比斯齿轮。",
        "This Abyss Gear does not fit this equipment." => "这个阿比斯齿轮与当前装备不匹配。",
        "Not a complete SAVE container." => "文件不是完整的游戏存档，请选择 save.save。",
        _ => ex.Message
    };

    async Task<object?> Route(string op, JsonElement arg)
    {
        switch (op)
        {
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
                using (var file = new OpenFileDialog { Title="选择主存档 save.save",Filter="游戏存档 (*.save)|*.save|所有文件|*.*" })
                {
                    if (file.ShowDialog(this)!=DialogResult.OK) return null;
                    return await Task.Run(()=>session.Open(file.FileName));
                }
            case "export":
                using (var folder = new FolderBrowserDialog { Description="选择导出位置，将自动新建独立存档文件夹",UseDescriptionForTitle=true,InitialDirectory=home })
                {
                    if (folder.ShowDialog(this)!=DialogResult.OK) return null;
                    return await Task.Run(()=>session.Export(folder.SelectedPath));
                }
            case "saveToNewSlot":
                return await Task.Run(()=>session.SaveToNewSlot(arg));
            case "showFolder":
                if (session.LastFolder is { } dir && Directory.Exists(dir))
                    Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
                return null;
            case "commit":
            case "restore":
                if (arg.Int("revision")!=session.Revision) throw new InvalidOperationException("存档已更新，请检查最新修改。");
                string? backup=op=="restore"?arg.Str("backup"):null;
                if (!Confirm((backup==null?"将修改写入以下存档吗？":"恢复选中的备份并放弃当前修改吗？")+
                    "\n\n"+session.Active!.FileName+"\n\n写入前会备份当前文件。请确保游戏已经退出。")) return null;
                return await Task.Run(()=>session.Commit(backup));
            case "change":
                return await Task.Run(()=>session.Change(arg.Str("command"),arg));
            default:
                return await Task.Run(()=>session.Read(op,arg));
        }
    }
}


