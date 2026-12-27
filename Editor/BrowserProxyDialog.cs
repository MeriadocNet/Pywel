using System.Globalization;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal static class BrowserProxyDialog
{
    internal static bool Edit(Form owner)
    {
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        bool? systemEnabled;
        try { systemEnabled=BrowserProxy.SystemEnabled(); }
        catch(IOException) { systemEnabled=null; }
        bool firstChoice=false,changed=false;
        BrowserProxy? saved;
        try
        {
            saved=BrowserProxy.Read(local,()=>{
                firstChoice=true;
                return systemEnabled??throw new IOException();
            });
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException) { saved=null; }

        Color dark=Color.FromArgb(25,28,31),surface=Color.FromArgb(36,40,43),border=Color.FromArgb(65,70,74);
        Color ink=Color.FromArgb(237,234,226),muted=Color.FromArgb(183,192,198),gold=Color.FromArgb(236,196,135);
        Color warning=Color.FromArgb(255,177,146),selected=Color.FromArgb(67,55,37);
        using var body=new Font("Microsoft YaHei UI",9.5f);
        using var heading=new Font(body.FontFamily,14f,FontStyle.Bold);
        using var small=new Font(body.FontFamily,9f);
        using var dialog=new Form
        {
            Text=Pick("Pywel · 代理设置","Pywel · Proxy settings"),Icon=owner.Icon,Font=body,
            StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
            ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false,BackColor=dark,ForeColor=ink,
            AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi,ClientSize=new Size(600,444)
        };
        dialog.SuspendLayout();
        Label Caption(string text,Rectangle bounds,Color color,Font? font=null)=>new()
        {
            Bounds=bounds,Text=text,ForeColor=color,Font=font??body,UseMnemonic=false,
            TextAlign=ContentAlignment.MiddleLeft,BackColor=Color.Transparent
        };
        RadioButton Mode(int n,string label)=>new()
        {
            Bounds=new(24+n*186,108,180,38),TabIndex=n,Appearance=Appearance.Button,
            Text=label,TextAlign=ContentAlignment.MiddleCenter,UseMnemonic=false,
            FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,BackColor=surface,
            FlatAppearance={BorderColor=border,CheckedBackColor=selected}
        };
        TextBox Entry(Rectangle bounds,string name,string hint,int max,int tab)=>new()
        {
            Bounds=bounds,TabIndex=tab,AccessibleName=name,PlaceholderText=hint,MaxLength=max,
            BorderStyle=BorderStyle.FixedSingle,BackColor=dark,ForeColor=ink,ShortcutsEnabled=true,
            AutoCompleteMode=AutoCompleteMode.None,AutoCompleteSource=AutoCompleteSource.None
        };
        Button ActionButton(string title,bool primary)=>new()
        {
            Bounds=new(primary?466:344,385,110,36),TabIndex=primary?7:8,Text=title,
            BackColor=primary?gold:surface,ForeColor=primary?dark:ink,UseVisualStyleBackColor=false,
            FlatStyle=FlatStyle.Flat,FlatAppearance={BorderColor=primary?gold:border}
        };

        var status=Caption(systemEnabled switch
        {
            true=>Pick("系统代理已启用","System proxy is on"),
            false=>Pick("系统代理未启用","System proxy is off"),
            null=>Pick("系统代理状态未知","System proxy status unknown")
        },new(340,20,236,32),muted,small);
        status.TextAlign=ContentAlignment.MiddleRight;
        var system=Mode(0,Pick("跟随系统","Use system proxy"));
        var off=Mode(1,Pick("关闭代理（直连）","Direct connection"));
        var custom=Mode(2,Pick("自定义代理","Custom proxy"));
        RadioButton[] modes=[system,off,custom];
        var panel=new Panel{Bounds=new(24,161,552,109),BackColor=surface,TabIndex=3};
        string schemeLabel=Pick("协议","Protocol"),hostLabel=Pick("主机地址","Host"),portLabel=Pick("端口","Port");
        var protocol=new ComboBox
        {
            Bounds=new(14,36,106,28),TabIndex=0,AccessibleName=schemeLabel,
            DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,
            BackColor=dark,ForeColor=ink,Items={"HTTP","HTTPS","SOCKS5"},SelectedIndex=0
        };
        var host=Entry(new(134,36,305,28),hostLabel,"127.0.0.1",512,1);
        var port=Entry(new(453,36,85,28),portLabel,"7890",8,2);
        panel.Controls.AddRange([
            Caption(schemeLabel,new(14,7,106,26),muted,small),protocol,
            Caption(hostLabel,new(134,7,305,26),muted,small),host,
            Caption(portLabel,new(453,7,85,26),muted,small),port,
            Caption(Pick("在主机栏粘贴 host:端口 或 socks5://host:端口 会替换对应设置。",
                "Paste host:port or socks5://host:port into Host to replace those fields."),
                new(14,70,524,29),muted,small)
        ]);
        var route=new Panel{Bounds=panel.Bounds,BackColor=surface};
        var routeTitle=Caption("",new(16,12,520,30),gold);
        var routeHelp=Caption("",new(16,44,520,52),ink,small);
        route.Controls.AddRange([routeTitle,routeHelp]);
        var feedback=Caption("",new(24,321,552,46),muted,small);
        var cancel=ActionButton(Pick("取消","Cancel"),false);
        var save=ActionButton(Pick("保存","Save"),true);
        cancel.DialogResult=DialogResult.Cancel;
        dialog.Controls.AddRange([
            Caption(Pick("内置浏览器代理","Browser proxy"),new(24,16,310,39),gold,heading),status,
            Caption(Pick("仅用于内置的 Nexus 登录和 Google 翻译，不会更改系统代理或 MOD 下载线路。",
                "Only Nexus sign-in and Google Translate inside Pywel use this setting. Windows settings and MOD downloads stay unchanged."),
                new(24,54,552,46),ink),
            system,off,custom,panel,route,
            Caption(Pick("更改会重启当前内置网页会话，可能需要重新登录。请自行在官网完成登录和验证。",
                "Changes restart the embedded browser session. You may need to sign in and verify your account again on Nexus."),
                new(24,278,552,45),ink),
            feedback,new Panel{Bounds=new(24,369,552,1),BackColor=border},cancel,save
        ]);

        void Feedback(string? error=null)
        {
            feedback.ForeColor=error==null?muted:warning;
            feedback.Text=error??(custom.Checked?
                Pick("不支持需要用户名和密码的代理。","Proxies requiring a username and password are not supported."):
                Pick("保存后，下次打开网页将沿用所选模式。","After saving, this choice applies each time you open a web page."));
            feedback.AccessibleDescription=feedback.Text;
        }
        void RefreshMode()
        {
            foreach(var item in modes)
            {
                item.ForeColor=item.Checked?gold:ink;
                item.FlatAppearance.BorderColor=item.Checked?gold:border;
            }
            panel.Visible=panel.Enabled=custom.Checked;
            route.Visible=!custom.Checked;
            if(system.Checked)
            {
                routeTitle.Text=Pick("由 Windows 选择连接方式","Windows manages the connection");
                routeHelp.Text=Pick("使用当前用户的代理设置，包括代理脚本和自动检测。系统没有可用的代理配置时，网页直接连接。",
                    "Uses the current Windows proxy settings, including setup scripts and automatic detection. Without a proxy configuration, pages connect directly.");
            }
            else if(off.Checked)
            {
                routeTitle.Text=Pick("直接连接网站","Connect directly to websites");
                routeHelp.Text=Pick("内置网页将跳过系统代理和自定义代理。若希望网页随 Windows 代理设置的变化切换，请选择“跟随系统”。",
                    "Built-in pages skip system and custom proxies. Select Use system proxy to follow changes to the Windows settings.");
            }
            else if(!custom.Checked)
            {
                routeTitle.Text=Pick("请选择连接方式","Choose a connection mode");
                routeHelp.Text=Pick("使用系统设置、直接连接，或填写自定义代理地址。",
                    "Use Windows settings, connect directly or enter a custom proxy.");
            }
            save.Enabled=modes.Any(m=>m.Checked);
            Feedback();
        }
        void ShowEndpoint(BrowserProxy proxy)
        {
            // Only canonical, validated endpoints ever reach the URI parser.
            var address=new Uri(proxy.Server,UriKind.Absolute);
            protocol.SelectedItem=address.Scheme.ToUpperInvariant();
            host.Text=address.Host;
            port.Text=address.Port.ToString(CultureInfo.InvariantCulture);
        }
        void InvalidAddress()=>Feedback(Pick(
            "请输入有效的主机和端口（1–65535）。地址不能包含路径、用户名或密码。",
            "Enter a valid host and port (1–65535) without a path, username or password."));
        BrowserProxy Selected()=>custom.Checked?BrowserProxy.FromFields(protocol.Text,host.Text,port.Text):
            new BrowserProxy(system.Checked?"system":"off");

        system.Checked=saved?.Mode=="system";
        off.Checked=saved?.Mode=="off";
        custom.Checked=saved?.Mode=="custom";
        if(saved is {Mode:"custom"})ShowEndpoint(saved);
        RefreshMode();
        if(saved==null)Feedback(firstChoice
            ? Pick("无法自动选择代理，请手动选择模式并保存。","Automatic selection failed. Choose a mode and save.")
            : Pick("无法读取已保存的代理设置。请重新选择模式并保存。",
                "Could not read saved proxy settings. Choose a mode and save to repair them."));
        foreach(var item in modes)item.CheckedChanged+=(_,_)=>RefreshMode();
        host.TextChanged+=(_,_)=>{
            if(host.Text.Contains('@'))
            {
                host.Clear();
                host.ClearUndo();
                InvalidAddress();
            }
            else Feedback();
        };
        port.TextChanged+=(_,_)=>Feedback();
        host.Leave+=(_,_)=>{
            if(!custom.Checked||!host.Text.Contains(':'))return;
            try { ShowEndpoint(Selected()); }
            catch(Exception e) when(e is ArgumentException or IOException){InvalidAddress();}
        };
        save.Click+=(_,_)=>{
            BrowserProxy choice;
            try { choice=Selected(); }
            catch(Exception e) when(e is ArgumentException or IOException){InvalidAddress();return;}
            try { choice.Save(local); }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Feedback(Pick("未能保存代理设置，请检查本机权限后重试。",
                    "Could not save proxy settings. Check local permissions and retry."));
                return;
            }
            // Persist an explicit choice even when it matches the automatic default.
            // Re-saving an existing profile must not disrupt an active sign-in.
            changed=firstChoice||choice!=saved;
            dialog.DialogResult=DialogResult.OK;
        };
        dialog.AcceptButton=save;
        dialog.CancelButton=cancel;
        dialog.ActiveControl=modes.FirstOrDefault(m=>m.Checked)??system;
        dialog.Load+=(_,_)=>{
            var area=Screen.FromControl(owner).WorkingArea;
            if(dialog.Width<=area.Width&&dialog.Height<=area.Height)return;
            dialog.AutoScroll=true;
            dialog.AutoScrollMinSize=dialog.ClientSize;
            dialog.Size=new(Math.Min(dialog.Width,area.Width),Math.Min(dialog.Height,area.Height));
            dialog.Location=new(area.X+(area.Width-dialog.Width)/2,area.Y+(area.Height-dialog.Height)/2);
        };
        dialog.ResumeLayout(true);
        return dialog.ShowDialog(owner)==DialogResult.OK&&changed;
    }
}
