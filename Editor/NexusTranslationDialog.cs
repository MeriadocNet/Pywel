using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

// Google renders the result itself. We never inject scripts, read the page, or pass
// a Nexus cookie or API key into this private controller.
internal sealed class NexusTranslationDialog : Form
{
    static readonly Color Base=Color.FromArgb(25,28,31),Surface=Color.FromArgb(37,41,44),
        Ink=Color.FromArgb(237,234,226),Gold=Color.FromArgb(236,196,135);
    readonly WebView2 browser=new(){Dock=DockStyle.Fill,DefaultBackgroundColor=Base,AllowExternalDrop=false};
    readonly Label placeholder=new(){Dock=DockStyle.Fill,Padding=new Padding(20),
        ForeColor=Ink,BackColor=Base,TextAlign=ContentAlignment.MiddleCenter,UseMnemonic=false};
    readonly Label status=new(){AutoEllipsis=true,Dock=DockStyle.Fill,ForeColor=Gold,UseMnemonic=false,
        TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(6,0,0,0)};
    readonly Label position=new(){AutoSize=true,Anchor=AnchorStyles.None,Margin=new Padding(10,0,6,0)};
    readonly string[] parts;
    readonly Button previous,next;
    int index;
    CoreWebView2? page;
    ulong activeNavigation;
    bool ClosingView=>IsDisposed||Disposing||!IsHandleCreated;

    internal static void ShowTranslation(Form owner,string[] parts,CancellationToken ct)
    {
        int segment=0;
        while(true)
        {
            ct.ThrowIfCancellationRequested();
            using var window=new NexusTranslationDialog(parts){Icon=owner.Icon};
            window.LoadPart(segment);
            _=window.Handle;
            using var registration=ct.Register(()=>{
                try {if(!window.ClosingView)window.BeginInvoke((Action)window.Close);}
                catch(InvalidOperationException) when(window.ClosingView){}
            });
            if(window.ShowDialog(owner)!=DialogResult.Retry)return;
            segment=window.index;
        }
    }

    internal NexusTranslationDialog(string[] segments)
    {
        if(segments.Length==0)throw new ArgumentException(nameof(segments));
        parts=segments;
        Text=Pick("Google 翻译 · 英语 → 简体中文 · Pywel","Google Translate · English → Simplified Chinese · Pywel");
        ShowInTaskbar=false;
        StartPosition=FormStartPosition.CenterParent;
        Font=new Font("Microsoft YaHei UI",9.5f);
        AutoScaleDimensions=new SizeF(96,96);
        AutoScaleMode=AutoScaleMode.Dpi;
        BackColor=Base;
        ForeColor=Ink;
        MinimizeBox=false;
        MinimumSize=new Size(770,440);
        ClientSize=new Size(1160,760);
        var layout=new TableLayoutPanel {Dock=DockStyle.Fill,RowCount=2,ColumnCount=1,Margin=Padding.Empty};
        layout.RowStyles.Add(new(SizeType.Absolute,57));
        layout.RowStyles.Add(new(SizeType.Percent,100));
        layout.ColumnStyles.Add(new(SizeType.Percent,100));
        var bar=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=1,ColumnCount=8,
            Padding=new Padding(10,6,12,6),Margin=Padding.Empty,BackColor=Surface};
        bar.RowStyles.Add(new(SizeType.Percent,100));
        bar.ColumnStyles.Add(new(SizeType.Percent,100));
        for(int i=0;i<7;i++)bar.ColumnStyles.Add(new(SizeType.AutoSize));
        Button ActionButton(string text)=>new(){Text=text,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
            MinimumSize=new Size(58,34),UseMnemonic=false,BackColor=Base,ForeColor=Ink,
            Anchor=AnchorStyles.Left,FlatStyle=FlatStyle.Flat,Padding=new Padding(8,2,8,2),
            Margin=new Padding(5,0,0,0),FlatAppearance={BorderColor=Color.FromArgb(73,78,81)}};
        previous=ActionButton(Pick("上一段","Previous"));
        next=ActionButton(Pick("下一段","Next"));
        var refresh=ActionButton(Pick("重新加载","Reload"));
        var external=ActionButton(Pick("用系统浏览器打开","Open in browser"));
        var proxy=ActionButton(Pick("网页代理","Web proxy"));
        proxy.Click+=(_,_)=>{if(BrowserProxyDialog.Edit(this))DialogResult=DialogResult.Retry;};
        var done=ActionButton(Pick("关闭","Close"));
        previous.Click+=(_,_)=>LoadPart(index-1);
        next.Click+=(_,_)=>LoadPart(index+1);
        refresh.Click+=async (_,_)=>{
            if(page!=null)LoadPart(index);
            else await Initialize();
        };
        external.Click+=(_,_)=>OpenInBrowser();
        done.Click+=(_,_)=>Close();
        CancelButton=done;
        Control[] tools=[status,previous,position,next,refresh,proxy,external,done];
        for(int i=0;i<tools.Length;i++)bar.Controls.Add(tools[i],i,0);
        var panel=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};
        panel.Controls.Add(browser);
        panel.Controls.Add(placeholder);
        layout.Controls.Add(bar,0,0);
        layout.Controls.Add(panel,0,1);
        Controls.Add(layout);
        LoadPart(0);
        Notice(Pick("正在打开 Google 翻译…","Opening Google Translate…"));
        Shown+=async (_,_)=>await Initialize();
        FormClosed+=(_,_)=>page=null;
    }

    protected override void OnLoad(EventArgs args)
    {
        base.OnLoad(args);
        var room=Screen.FromControl(Owner??this).WorkingArea;
        if(Width>room.Width||Height>room.Height)WindowState=FormWindowState.Maximized;
    }

    bool starting;
    async Task Initialize()
    {
        if(starting)return;
        starting=true;
        try
        {
            var core=await PrivateWebView.Open(browser,translation:true);
            if(core==null||ClosingView)return;
            ConfigureBrowser(core);
            page=core;
            LoadPart(index);
        }
        catch(Exception e) when(e is not OutOfMemoryException)
        {
            if(!ClosingView)Unavailable();
        }
        finally {starting=false;}
    }

    internal void ConfigureBrowser(CoreWebView2 core)
    {
        PrivateWebView.Restrict(core);
        core.NewWindowRequested+=(_,e)=>e.Handled=true;
        core.NavigationStarting+=(_,e)=>{
            if(ClosingView||!NexusTranslation.TrustedPage(e.Uri)){e.Cancel=true;return;}
            activeNavigation=e.NavigationId;
            status.Text=Pick("正在加载 Google 翻译…","Loading Google Translate…");
        };
        core.NavigationCompleted+=(_,e)=>{
            if(ClosingView||page!=core||activeNavigation!=e.NavigationId||
                e.WebErrorStatus==CoreWebView2WebErrorStatus.OperationCanceled)return;
            if(!e.IsSuccess||e.HttpStatusCode>=400||!NexusTranslation.TrustedPage(core.Source))
            {
                Notice(Pick("无法打开 Google 翻译。请检查网页代理后重试，或用系统浏览器打开本段。",
                    "Google Translate is unavailable. Check the web proxy or open this section in your browser."));
                return;
            }
            status.Text=new Uri(core.Source).Host;
            placeholder.Visible=false;
            browser.Visible=true;
        };
        core.ProcessFailed+=(_,e)=>{
            if(!ClosingView&&e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or
                CoreWebView2ProcessFailedKind.RenderProcessExited)Unavailable();
        };
    }

    void LoadPart(int selected)
    {
        if(selected<0||selected>=parts.Length)return;
        index=selected;
        previous.Enabled=index>0;
        next.Enabled=index+1<parts.Length;
        position.Text=$"{index+1} / {parts.Length}";
        if(page==null)return;
        try
        {
            status.Text=Pick("正在加载 Google 翻译…","Loading Google Translate…");
            placeholder.Visible=false;
            browser.Visible=true;
            page.Navigate(NexusTranslation.Url(parts[index]));
        }
        catch(Exception e) when(e is not OutOfMemoryException){Unavailable();}
    }

    void Notice(string message)
    {
        status.Text="translate.google.com";
        placeholder.Text=message;
        placeholder.Visible=true;
        placeholder.BringToFront();
    }

    void Unavailable()
    {
        page=null;
        Notice(Pick("私密浏览器无法启动。请检查网页代理，或用系统浏览器打开本段。",
            "The private browser is unavailable. Check Web proxy or open this section in your browser."));
    }

    void OpenInBrowser()
    {
        // Recreate the destination from our own excerpt. Ignore redirects and website state.
        try { Process.Start(new ProcessStartInfo(NexusTranslation.Url(parts[index])){UseShellExecute=true}); }
        catch(Exception e) when(e is not OutOfMemoryException)
        {
            status.Text=Pick("无法启动系统浏览器","Could not start your browser");
        }
    }
}
