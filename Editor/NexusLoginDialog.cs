using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

// A separate native window keeps the site, the masked key field and the editor's
// privileged local WebView in distinct trust boundaries. Never inject page scripts.
internal sealed class NexusLoginDialog : Form
{
    static readonly Color Base=Color.FromArgb(25,28,31), Surface=Color.FromArgb(36,40,43),
        Border=Color.FromArgb(65,70,74), Ink=Color.FromArgb(237,234,226),
        Muted=Color.FromArgb(183,192,198), Gold=Color.FromArgb(236,196,135),
        Warning=Color.FromArgb(255,177,146);
    readonly WebView2 browser=new(){ Dock=DockStyle.Fill,DefaultBackgroundColor=Base,AllowExternalDrop=false };
    readonly Label placeholder=new(){Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleCenter,ForeColor=Muted,
        BackColor=Base,Padding=new Padding(30)};
    readonly Label address=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,
        UseMnemonic=false, ForeColor=Ink,BackColor=Base,Padding=new Padding(10,0,4,0),Margin=new Padding(6,3,6,3)};
    readonly Label feedback=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,ForeColor=Muted};
    readonly TextBox key=new(){UseSystemPasswordChar=true,MaxLength=NexusLoginPolicy.MaxKeyLength+1,
        AccessibleName="Personal API Key",BorderStyle=BorderStyle.FixedSingle,BackColor=Base,ForeColor=Ink,
        AutoCompleteMode=AutoCompleteMode.None,AutoCompleteSource=AutoCompleteSource.None,
        Anchor=AnchorStyles.Left|AnchorStyles.Right,Margin=new Padding(0,0,6,0)};
    readonly Button back,refresh,signin,keys,external,paste,connect,cancel,proxy;
    readonly CheckBox remember=new(){
        AutoSize=true,Anchor=AnchorStyles.Left,ForeColor=Ink,UseMnemonic=false,Margin=new Padding(0),
        Text=Pick("记住 API 密钥，下次打开 MOD 管理器时自动连接",
            "Remember API key and connect automatically when I open the mod manager")
    };
    bool previouslySaved;
    readonly CancellationTokenSource lifetime=new();
    readonly NexusClient nexus;
    NexusClient.VerifiedLogin? verified;
    CancellationTokenSource? sso;
    string? grant;
    CoreWebView2? page;
    bool closing,checking,failedBrowser;
    bool ClosedOrClosing=>closing||IsDisposed||Disposing;

    internal static (NexusClient.VerifiedLogin Login,bool Remember)? ShowSignIn(Form owner,NexusClient nexus,bool saved,CancellationToken ct)
    {
        bool rememberKey=saved;
        while(true)
        {
            ct.ThrowIfCancellationRequested();
            using var window=new NexusLoginDialog(nexus){Icon=owner.Icon,previouslySaved=saved};
            window.remember.Checked=rememberKey;
            _=window.Handle;
            using var registration=ct.Register(()=>window.Post(window.Close));
            var result=window.ShowDialog(owner);
            ct.ThrowIfCancellationRequested();
            rememberKey=window.remember.Checked;
            if(result==DialogResult.Retry)continue;
            return result==DialogResult.OK&&window.verified is { } login?(login,rememberKey):null;
        }
    }

    internal NexusLoginDialog(NexusClient nexus)
    {
        this.nexus=nexus;
        Text=Pick("连接 Nexus Mods · Pywel","Connect to Nexus Mods · Pywel")+
            (PywelBuild.UnfinishedMods?Pick(" · MOD 管理器尚未完成"," · Mod manager unfinished"):"");
        StartPosition=FormStartPosition.CenterParent;
        MinimizeBox=false;
        ShowInTaskbar=false;
        Font=new Font("Microsoft YaHei UI",9.5f);
        AutoScaleDimensions=new SizeF(96,96);
        AutoScaleMode=AutoScaleMode.Dpi;
        BackColor=Base;
        ForeColor=Ink;
        ClientSize=new Size(1100,788);
        MinimumSize=new Size(764,510);
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,ColumnCount=1,RowCount=3};
        layout.ColumnStyles.Add(new(SizeType.Percent,100));
        layout.RowStyles.Add(new(SizeType.Absolute,54));
        layout.RowStyles.Add(new(SizeType.Percent,100));
        layout.RowStyles.Add(new(SizeType.Absolute,176));
        Controls.Add(layout);

        static Button ActionButton(string title,bool primary=false)=>new(){
            Text=title,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,MinimumSize=new Size(58,34),
            Anchor=AnchorStyles.Left,FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,UseMnemonic=false,
            Padding=new Padding(7,2,7,2),Margin=new Padding(4,0,0,0),
            FlatAppearance={BorderColor=primary?Gold:Border},BackColor=primary?Gold:Surface,ForeColor=primary?Base:Ink
        };
        var bar=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=new Padding(10,7,12,7),
            ColumnCount=6,RowCount=1,BackColor=Surface};
        for(int i=0;i<6;i++)bar.ColumnStyles.Add(i==2?new(SizeType.Percent,100):new(SizeType.AutoSize));
        bar.RowStyles.Add(new(SizeType.Percent,100));
        back=ActionButton(Pick("返回","Back"));
        refresh=ActionButton(Pick("刷新","Reload"));
        signin=ActionButton(Pick("登录页","Sign in"));
        keys=ActionButton(Pick("密钥页","API keys"));
        external=ActionButton(Pick("用系统浏览器打开","Open in browser"));
        address.AccessibleName=Pick("当前网站","Current website");
        address.Text="Nexus Mods";
        back.Enabled=refresh.Enabled=signin.Enabled=keys.Enabled=false;
        bar.Controls.Add(back,0,0);bar.Controls.Add(refresh,1,0);bar.Controls.Add(address,2,0);
        bar.Controls.Add(signin,3,0);bar.Controls.Add(keys,4,0);bar.Controls.Add(external,5,0);
        layout.Controls.Add(bar,0,0);

        var viewport=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty,BackColor=Base};
        placeholder.Text=Pick("正在打开 Nexus 私密登录窗口…","Opening a private Nexus sign-in window…");
        viewport.Controls.Add(browser);
        viewport.Controls.Add(placeholder);
        placeholder.BringToFront();
        layout.Controls.Add(viewport,0,1);

        var footer=new TableLayoutPanel {Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=new Padding(16,4,16,6),
            ColumnCount=4,RowCount=4,BackColor=Surface};
        footer.RowStyles.Add(new(SizeType.Absolute,45));
        footer.RowStyles.Add(new(SizeType.Absolute,41));
        footer.RowStyles.Add(new(SizeType.Absolute,39));
        footer.RowStyles.Add(new(SizeType.Percent,100));
        footer.ColumnStyles.Add(new(SizeType.Percent,100));
        for(int i=1;i<4;i++)footer.ColumnStyles.Add(new(SizeType.AutoSize));
        var instructions=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Gold,UseMnemonic=false,
            Text=Pick("登录官网后打开「密钥页」，在 Personal API Key 下生成或显示密钥，复制后点「粘贴并连接」。",
                "Sign in and open API keys. Under Personal API Key, generate or reveal your key, copy it, then choose Paste and connect.")};
        footer.Controls.Add(instructions,0,0);
        footer.SetColumnSpan(instructions,4);
        key.PlaceholderText=Pick("Personal API Key · 请勿输入网站密码","Personal API Key · Never enter your password");
        paste=ActionButton(Pick("粘贴并连接","Paste and connect"),true);
        connect=ActionButton(Pick("连接","Connect"));
        cancel=ActionButton(Pick("取消","Cancel"));
        proxy=ActionButton(Pick("网页代理","Web proxy"));
        proxy.Click+=(_,_)=>{
            if(!checking&&BrowserProxyDialog.Edit(this))DialogResult=DialogResult.Retry;
        };
        connect.Enabled=false;
        footer.Controls.Add(key,0,1);footer.Controls.Add(paste,1,1);
        footer.Controls.Add(connect,2,1);footer.Controls.Add(cancel,3,1);
        footer.Controls.Add(remember,0,2);footer.SetColumnSpan(remember,3);
        footer.Controls.Add(proxy,3,2);
        footer.Controls.Add(feedback,0,3);footer.SetColumnSpan(feedback,4);
        layout.Controls.Add(footer,0,2);
        remember.CheckedChanged+=(_,_)=>{if(!checking)Feedback(Privacy());};
        Feedback(Privacy());
        CancelButton=cancel;
        cancel.Click+=(_,_)=>Close();
        back.Click+=(_,_)=>{if(page?.CanGoBack==true)page.GoBack();};
        refresh.Click+=(_,_)=>page?.Reload();
        signin.Click+=(_,_)=>Browse(NexusLoginPolicy.SignInPage);
        keys.Click+=(_,_)=>UsePersonalKey();
        external.Click+=(_,_)=>OpenExternal();
        key.TextChanged+=(_,_)=>connect.Enabled=!checking&&key.TextLength>0;
        key.KeyDown+=(_,e)=>{
            if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;connect.PerformClick();}
        };
        connect.Click+=async (_,_)=>await Submit(false);
        paste.Click+=async (_,_)=>await Submit(true);
        Shown+=async (_,_)=>await InitializeBrowser();
        FormClosed+=(_,_)=>Stop();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var room=Screen.FromControl(Owner??this).WorkingArea;
        if(Width>room.Width||Height>room.Height)WindowState=FormWindowState.Maximized;
    }

    string Privacy()=>remember.Checked?
        Pick("仅保存在本机当前用户的 Windows 凭据管理器中。共享账号请勿勾选。",
            "Saved in Windows Credential Manager for this user on this PC. Avoid shared accounts."):
        previouslySaved?Pick("本次连接成功后会删除之前保存的密钥。取消不会改变设置。",
            "Connecting will remove the previously saved key. Cancel to keep it."):
        Pick("仅本次会话使用。若官网反复验证，请用系统浏览器打开，再回到这里连接。",
            "Session only. If verification loops, open the site in your browser and return here to connect.");

    void Feedback(string text,bool warn=false)
    {
        feedback.ForeColor=warn?Warning:Muted;
        feedback.Text=text;
        feedback.AccessibleDescription=text;
    }

    void Post(Action work)
    {
        if(ClosedOrClosing||!IsHandleCreated)return;
        try { BeginInvoke((Action)(()=>{if(!ClosedOrClosing)work();})); }
        catch(InvalidOperationException) when(ClosedOrClosing||!IsHandleCreated){ }
    }

    async Task InitializeBrowser()
    {
        try
        {
            var core=await PrivateWebView.Open(browser,translation:false);
            if(ClosedOrClosing||core==null)return;
            ConfigureBrowser(core);
            page=core;
            refresh.Enabled=keys.Enabled=signin.Enabled=true;
            if(NexusLoginPolicy.ApplicationSlug() is { } slug)
            {
                _=Authorize(slug);
                return;
            }
            Browse(NexusLoginPolicy.SignInPage);
        }
        catch(Exception ex) when(ex is not OutOfMemoryException)
        {
            if(!ClosedOrClosing)BrowserUnavailable();
        }
    }

    // No editor virtual hosts, script bridge, saved logins, arbitrary popups or downloads.
    // Third-party challenge frames remain available inside the official sign-in page.
    internal void ConfigureBrowser(CoreWebView2 core)
    {
        PrivateWebView.Restrict(core);
        core.NewWindowRequested+=(_,e)=>{
            e.Handled=true;
            if(!e.IsUserInitiated||!NexusLoginPolicy.TrustedPage(e.Uri))return;
            string url=e.Uri;
            Post(()=>Browse(url));
        };
        core.NavigationStarting+=(_,e)=>{
            if(!NexusLoginPolicy.TrustedPage(e.Uri))
            {
                e.Cancel=true;
                if(!ClosedOrClosing&&!checking)Feedback(Pick("此窗口仅允许打开 Nexus 官方页面。",
                    "Only the official Nexus sign-in and settings sites can open here."),true);
                return;
            }
            if(ClosedOrClosing){e.Cancel=true;return;}
            address.Text=NexusLoginPolicy.Origin(e.Uri);
        };
        core.SourceChanged+=(_,_)=>{
            if(!ClosedOrClosing&&NexusLoginPolicy.TrustedPage(core.Source))
                address.Text=NexusLoginPolicy.Origin(core.Source);
        };
        core.HistoryChanged+=(_,_)=>{if(!ClosedOrClosing)back.Enabled=core.CanGoBack;};
        core.NavigationCompleted+=(_,e)=>{
            if(ClosedOrClosing||failedBrowser||e.WebErrorStatus==CoreWebView2WebErrorStatus.OperationCanceled)return;
            if(!e.IsSuccess||!NexusLoginPolicy.TrustedPage(core.Source))
            {
                placeholder.Text=Pick("无法打开 Nexus 登录页面。请检查网页代理、刷新重试或改用系统浏览器。",
                    "Nexus sign-in is unavailable. Check the web proxy, reload or use your browser.");
                placeholder.Visible=true;
                placeholder.BringToFront();
                browser.Visible=false;
                return;
            }
            placeholder.Visible=false;
            browser.Visible=true;
            if(!checking&&e.HttpStatusCode>=400)Feedback(Pick("如遇访问限制或验证循环，请用系统浏览器登录，再回到这里连接。",
                "If access is blocked or verification loops, sign in using your browser and return here."),true);
            if(grant==null&&sso==null&&!checking&&NexusLoginPolicy.IsHomeAfterSignIn(core.Source,visitedLogin))
            {
                visitedLogin=false;
                Post(()=>Browse(NexusClient.KeysPage));
            }
        };
        core.ProcessFailed+=(_,e)=>{
            if(e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or
                CoreWebView2ProcessFailedKind.RenderProcessExited)Post(BrowserUnavailable);
        };
    }

    bool visitedLogin;
    void Browse(string url)
    {
        if(ClosedOrClosing||page==null||!NexusLoginPolicy.TrustedPage(url))return;
        visitedLogin=url==NexusLoginPolicy.SignInPage;
        try
        {
            browser.Visible=true;
            placeholder.Visible=false;
            page.Navigate(url);
        }
        catch(Exception ex) when(ex is not OutOfMemoryException){BrowserUnavailable();}
    }

    void BrowserUnavailable()
    {
        failedBrowser=true;
        page=null;
        back.Enabled=refresh.Enabled=keys.Enabled=signin.Enabled=false;
        placeholder.Text=Pick("无法启动私密浏览器。请检查「网页代理」，或用系统浏览器登录后在此处连接。",
            "Private browser unavailable. Check Web proxy or sign in using your browser and return here to connect.");
        browser.Visible=false;
        placeholder.Visible=true;
        placeholder.BringToFront();
    }

    void OpenExternal()
    {
        // Always open the original public destination, never a login form or redirect URL.
        string url=grant??NexusClient.KeysPage;
        if(!NexusLoginPolicy.TrustedPage(url))return;
        try { Process.Start(new ProcessStartInfo(url){UseShellExecute=true}); }
        catch(Exception ex) when(ex is not OutOfMemoryException)
        {
            Feedback(Pick("无法启动系统浏览器，请手动打开 Nexus 的 API 密钥设置。",
                "Could not open your browser. Open the API keys page on Nexus manually."),true);
        }
    }

    void EndGrant()
    {
        grant=null;
        var source=sso;
        sso=null;
        source?.Cancel();
    }

    void UsePersonalKey()
    {
        EndGrant();
        if(!checking)Feedback(Privacy());
        Browse(NexusClient.KeysPage);
    }

    async Task Authorize(string slug)
    {
        using var session=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        sso=session;
        placeholder.Text=Pick("正在连接 Nexus 授权服务…","Connecting to Nexus authorization…");
        try
        {
            var reply=await NexusSso.AuthorizeAsync(slug,uri=>Post(()=>{
                if(sso!=session||checking||!NexusLoginPolicy.TrustedPage(uri.AbsoluteUri))return;
                grant=uri.AbsoluteUri;
                Feedback(Pick("请在官网批准 Pywel 连接。也可点「密钥页」手动连接。",
                    "Authorize Pywel on Nexus, or open API keys to connect manually."));
                Browse(grant);
            }),session.Token);
            if(sso==session&&!ClosedOrClosing&&!checking)await Verify(reply);
        }
        catch(Exception ex) when(ex is not OutOfMemoryException)
        {
            if(sso!=session||ClosedOrClosing||checking)return;
            UsePersonalKey();
            Feedback(Pick("未完成 Nexus 授权。可改用个人密钥，或关闭窗口后重试。",
                "Nexus authorization did not complete. Use a personal key or reopen this window to retry."),true);
        }
        finally { if(sso==session){sso=null;grant=null;} }
    }

    async Task Submit(bool pasteNow)
    {
        if(checking||ClosedOrClosing)return;
        if(pasteNow)
        {
            // Explicit user action only. No clipboard monitor or access to the page DOM.
            try { key.Clear();key.Paste(); }
            catch(Exception ex) when(ex is not OutOfMemoryException)
            {
                Feedback(Pick("粘贴失败，请在密钥框中按 Ctrl+V，再点连接。",
                    "Paste failed. Press Ctrl+V in the key field and select Connect."),true);
                return;
            }
        }
        string text=key.Text.Trim();
        key.Clear();
        if(!NexusLoginPolicy.ValidKey(text))
        {
            Feedback(NexusLoginPolicy.LoginError(new ArgumentException()),true);
            key.Focus();
            return;
        }
        await Verify(text);
    }

    async Task Verify(string text)
    {
        if(checking||ClosedOrClosing)return;
        EndGrant();
        checking=true;
        proxy.Enabled=remember.Enabled=key.Enabled=paste.Enabled=connect.Enabled=false;
        Feedback(Pick("正在向 Nexus 验证密钥…","Verifying the key with Nexus…"));
        var ct=lifetime.Token;
        try
        {
            var result=await nexus.VerifyLogin(text,ct);
            if(ClosedOrClosing||ct.IsCancellationRequested)return;
            verified=result;
            DialogResult=DialogResult.OK;
        }
        catch(Exception error) when(error is not OutOfMemoryException)
        {
            if(!ClosedOrClosing&&!ct.IsCancellationRequested)Feedback(NexusLoginPolicy.LoginError(error),true);
        }
        finally
        {
            text=string.Empty;
            checking=false;
            if(!ClosedOrClosing&&verified==null){proxy.Enabled=remember.Enabled=key.Enabled=paste.Enabled=true;key.Focus();}
        }
    }

    void Stop()
    {
        if(closing)return;
        closing=true;
        lifetime.Cancel();
        EndGrant();
        if(!key.IsDisposed)key.Clear();
        page=null;
        lifetime.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing)Stop();
        base.Dispose(disposing);
    }
}
