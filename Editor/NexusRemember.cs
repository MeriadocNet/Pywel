using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed partial class NexusClient
{
    // The desktop window creates this controller only for the mod manager. A scan can report
    // availability but never publishes a key or signs in from a background job.
    internal sealed class KeyMemory(NexusClient client, INexusCredentialStore store)
    {
        internal bool Saved {get;private set;}
        internal bool Unreadable {get;private set;}
        string? notice;
        internal string? TakeNotice()=>Interlocked.Exchange(ref notice,null);

        bool Read(out string? value)
        {
            try
            {
                value=store.Read();
                Saved=value!=null;
                Unreadable=false;
                return true;
            }
            catch(IOException)
            {
                value=null;
                Saved=false;
                Unreadable=true;
                notice=Pick("Windows 无法读取 Nexus 密钥。请手动连接，或在管理设置中删除旧密钥。",
                    "Windows cannot read the Nexus key. Connect manually or remove the old key in Settings.");
                return false;
            }
        }

        internal void CheckSaved()=>Read(out _);

        // Only a key previously accepted by VerifyLogin is eligible for persistence.
        // The WebView can request a preference change, never supply the value to save.
        internal void Remember(bool enabled,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            notice=null;
            if(enabled)
            {
                if(client.User==null||client.apiKey is not { } verified)
                    throw new InvalidOperationException(Pick("请先连接 Nexus。","Connect to Nexus first."));
                try
                {
                    store.Save(verified);
                    Saved=true;
                    Unreadable=false;
                }
                catch(IOException)
                {
                    notice=Saved?Pick("未能替换已保存的密钥。当前连接可用，下次可能仍会使用之前的账号。",
                        "Could not replace the saved key. This session works, but the previous account may reconnect next time."):
                        Pick("Windows 未能保存密钥。本次连接可用，退出后需要重新连接。",
                        "Windows could not save the key. You are connected for this session only.");
                }
                return;
            }
            try
            {
                store.Delete();
                Saved=false;
                Unreadable=false;
            }
            catch(IOException)
            {
                notice=Pick("未能删除保存的 Nexus 密钥，请在 Windows 凭据管理器中检查。",
                    "Could not remove the saved Nexus key. Check Windows Credential Manager.");
            }
        }

        internal Account Accept(VerifiedLogin login,bool remember,CancellationToken ct)
        {
            var user=login.Accept(ct);
            // Treat account activation and the explicit preference as a single confirmed action.
            // A storage failure must not make a successful connection look like a failed login.
            if(remember||Saved)Remember(remember,CancellationToken.None);
            return user;
        }

        internal async Task<Account?> Reconnect(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            notice=null;
            if(client.User!=null)return client.User;
            if(!Read(out var key)||key==null)return null;
            if(!NexusLoginPolicy.ValidKey(key))
            {
                notice=Pick("保存的密钥格式无效，请重新连接或在管理设置中删除。",
                    "The saved key is invalid. Connect again or remove it in Settings.");
                return null;
            }
            var start=client.catalog;
            bool StillCurrent()
            {
                if(!ReferenceEquals(start,client.catalog)||!Read(out var current))return false;
                if(current==key)return true;
                notice=Pick("已保存的密钥发生变化，请重新连接。","The saved key changed. Connect again.");
                return false;
            }
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            try
            {
                var login=await client.VerifyLogin(key,timeout.Token);
                timeout.Token.ThrowIfCancellationRequested();
                // Another window or Windows Credential Manager could have replaced the key
                // during the request. A stale response cannot activate the previous account.
                if(!StillCurrent())return null;
                return login.Accept(timeout.Token);
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
            catch(Exception ex) when(ex is IOException or InvalidDataException or OperationCanceledException or ArgumentException)
            {
                ct.ThrowIfCancellationRequested();
                if(!StillCurrent())return null;
                notice=ex switch
                {
                    AccessError {Status:400 or 401}=>Pick("Nexus 不接受已保存的 API 密钥。请重新连接，或在管理设置中删除密钥。",
                        "Nexus rejected the saved API key. Connect again or remove it in Settings."),
                    AccessError {Status:403 or 429}=>NexusLoginPolicy.LoginError(ex),
                    _=>Pick("暂时无法自动连接 Nexus。已保留密钥，可稍后重试。",
                        "Could not reconnect to Nexus. The key is still saved. Try again later.")
                };
                return null;
            }
        }
    }
}
