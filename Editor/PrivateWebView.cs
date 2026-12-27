using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Pywel;

// Never reuse the editor's privileged WebView or a sign-in profile for another site.
internal static class PrivateWebView
{
    internal static Task<CoreWebView2?> Open(WebView2 browser,bool translation)
    {
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return OpenIsolated(browser,translation,local,BrowserProxy.Read(local));
    }

    internal static async Task<CoreWebView2?> OpenIsolated(WebView2 browser,bool translation,string local,BrowserProxy proxy)
    {
        // WebView2 shares a browser process for the same data directory. An earlier
        // process can outlive a modal window, so key the directory by route as well.
        var data=Path.Combine(local,"PywelEditor",translation?"TranslationBrowser":"NexusBrowser",proxy.ProfileTag);
        var environment=new CoreWebView2EnvironmentOptions{AdditionalBrowserArguments=proxy.Arguments};
        var env=await CoreWebView2Environment.CreateAsync(null,data,environment);
        if(browser.IsDisposed||browser.Disposing)return null;
        var options=env.CreateCoreWebView2ControllerOptions();
        options.ProfileName=translation?"GoogleTranslate":"NexusSignIn";
        options.IsInPrivateModeEnabled=true;
        await browser.EnsureCoreWebView2Async(env,options);
        return browser.IsDisposed||browser.Disposing?null:browser.CoreWebView2;
    }

    internal static void Restrict(CoreWebView2 core)
    {
        if(!core.Profile.IsInPrivateModeEnabled)throw new InvalidOperationException();
        var settings=core.Settings;
        settings.IsWebMessageEnabled=false;
        settings.AreHostObjectsAllowed=false;
        settings.AreDevToolsEnabled=false;
        settings.AreDefaultContextMenusEnabled=false;
        settings.AreBrowserAcceleratorKeysEnabled=false;
        settings.IsPasswordAutosaveEnabled=false;
        settings.IsGeneralAutofillEnabled=false;
        settings.IsStatusBarEnabled=false;
        settings.IsBuiltInErrorPageEnabled=false;
        settings.IsReputationCheckingRequired=true;
        core.LaunchingExternalUriScheme+=(_,e)=>e.Cancel=true;
        core.DownloadStarting+=(_,e)=>{e.Cancel=true;e.Handled=true;};
        core.BasicAuthenticationRequested+=(_,e)=>e.Cancel=true;
        core.ServerCertificateErrorDetected+=(_,e)=>e.Action=CoreWebView2ServerCertificateErrorAction.Cancel;
        core.PermissionRequested+=(_,e)=>{
            e.State=CoreWebView2PermissionState.Deny;
            e.SavesInProfile=false;
        };
    }
}
