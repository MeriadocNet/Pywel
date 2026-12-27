using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

// Nexus SSO protocol 2. https://github.com/Nexus-Mods/sso-integration-demo
// The caller supplies its Nexus-issued application reference and validates the returned key
// with NexusClient.Connect. Neither the connection token nor the key belongs in the UI.
internal sealed class NexusSso
{
    NexusSso() { }
    static readonly Uri Service=new("wss://sso.nexusmods.com/");
    static readonly UTF8Encoding Utf8=new(false,true);
    const int MaxMessage=16<<10, Attempts=3;

    // This checks syntax only. Registration is handled by the Nexus Mods team.
    internal static bool ValidSlug(string? slug)=>slug is {Length:>0 and <=128} &&
        char.IsAsciiLetterOrDigit(slug[0]) && char.IsAsciiLetterOrDigit(slug[^1]) &&
        slug.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_');

    internal static Task<string> AuthorizeAsync(string slug,Action<Uri> ready,CancellationToken ct)=>
        AuthorizeAsync(slug,ready,ct,()=>new Channel(),TimeSpan.FromMinutes(5),
            TimeSpan.FromSeconds(20),TimeSpan.FromSeconds(5));

    // Each request owns its socket and its in-memory resume state, including during retries.
    internal interface IChannel : IDisposable
    {
        Task Connect(Uri uri,CancellationToken ct);
        ValueTask Send(ReadOnlyMemory<byte> payload,CancellationToken ct);
        ValueTask<ValueWebSocketReceiveResult> Receive(Memory<byte> buffer,CancellationToken ct);
    }

    sealed class Channel : IChannel
    {
        readonly ClientWebSocket socket=new();
        readonly HttpMessageInvoker http=new(new SocketsHttpHandler{UseCookies=false,AllowAutoRedirect=false});
        public async Task Connect(Uri uri,CancellationToken ct)
        {
            socket.Options.CollectHttpResponseDetails=true;
            socket.Options.KeepAliveInterval=TimeSpan.FromSeconds(20);
            socket.Options.KeepAliveTimeout=TimeSpan.FromSeconds(10);
            try { await socket.ConnectAsync(uri,http,ct); }
            catch(WebSocketException) when((int)socket.HttpStatusCode is >=300 and <500)
            {
                // Never follow redirects, repeat an authorization refusal, or retry a rate limit.
                throw (int)socket.HttpStatusCode switch
                {
                    401 or 403=>Denied(),
                    429=>new Failure(Pick("Nexus 授权请求过于频繁，请稍后重试。","Too many Nexus sign-in requests. Try again later.")),
                    _=>Unavailable()
                };
            }
        }
        public ValueTask Send(ReadOnlyMemory<byte> payload,CancellationToken ct)=>
            socket.SendAsync(payload,WebSocketMessageType.Text,true,ct);
        public async ValueTask<ValueWebSocketReceiveResult> Receive(Memory<byte> buffer,CancellationToken ct)
        {
            var result=await socket.ReceiveAsync(buffer,ct);
            if(result.MessageType==WebSocketMessageType.Close && socket.CloseStatus is WebSocketCloseStatus.PolicyViolation or
                WebSocketCloseStatus.ProtocolError or WebSocketCloseStatus.InvalidPayloadData)throw Denied();
            return result;
        }
        public void Dispose(){socket.Dispose();http.Dispose();}
    }

    // Deliberately omit inner exceptions, server errors, close reasons and response bodies.
    sealed class Failure(string message) : IOException(message);
    static Failure Denied()=>new(Pick("Nexus 拒绝了此次授权，或请求已失效。","Nexus refused the authorization or the request expired."));
    static Failure Invalid()=>new(Pick("Nexus 授权响应格式无效。","Invalid Nexus authorization response."));
    static Failure Unavailable()=>new(Pick("无法连接 Nexus 授权服务，请检查网络后重试。",
        "Cannot reach Nexus sign-in. Check your connection and try again."));
    static Failure TimeoutError()=>new(Pick("Nexus 授权已超时，请重新登录。","Nexus authorization timed out. Sign in again."));

    internal static async Task<string> AuthorizeAsync(string slug,Action<Uri> ready,CancellationToken ct,
        Func<IChannel> open,TimeSpan lifetime,TimeSpan handshake,TimeSpan retryDelay)
    {
        if(!ValidSlug(slug))throw new Failure(Pick("请先配置 Nexus 分配的应用标识。","Configure the application reference issued by Nexus first."));
        using var job=CancellationTokenSource.CreateLinkedTokenSource(ct);
        job.CancelAfter(lifetime);
        string? token=null;
        Guid id=Guid.Empty;
        try
        {
            for(int attempt=0;attempt<Attempts;attempt++)
            {
                job.Token.ThrowIfCancellationRequested();
                if(attempt>0)await Task.Delay(retryDelay,job.Token);
                // If no token arrived there is no safe way to resume that request ID.
                if(token==null)id=Guid.NewGuid();
                using var exchange=CancellationTokenSource.CreateLinkedTokenSource(job.Token);
                exchange.CancelAfter(handshake);
                try
                {
                    using var channel=open();
                    await channel.Connect(Service,exchange.Token);
                    var hello=JsonSerializer.SerializeToUtf8Bytes(new{id,token,protocol=2});
                    try { await channel.Send(hello,exchange.Token); }
                    finally { CryptographicOperations.ZeroMemory(hello); }
                    // A resumed session may deliver the pending key without a second acknowledgement.
                    if(token!=null)exchange.CancelAfter(Timeout.InfiniteTimeSpan);
                    bool acknowledged=false;
                    while(true)
                    {
                        var (key,value)=await Read(channel,exchange.Token);
                        exchange.Token.ThrowIfCancellationRequested();
                        if(key)return token!=null ? value : throw Invalid();
                        if(acknowledged)throw Invalid();
                        acknowledged=true;
                        exchange.CancelAfter(Timeout.InfiniteTimeSpan);
                        bool first=token==null;
                        token=value;
                        if(!first)continue;
                        try { ready(new Uri($"https://www.nexusmods.com/sso?id={id:D}&application={slug}")); }
                        catch { throw new Failure(Pick("无法打开 Nexus 授权页面。","Cannot open the Nexus authorization page.")); }
                    }
                }
                catch(Failure){throw;}
                catch(Exception e) when(e is WebSocketException or HttpRequestException or IOException or OperationCanceledException)
                {
                    job.Token.ThrowIfCancellationRequested();
                    if(attempt+1==Attempts)throw exchange.IsCancellationRequested ? TimeoutError() : Unavailable();
                }
            }
            throw Unavailable();
        }
        catch(Exception) when(ct.IsCancellationRequested)
        {
            throw new OperationCanceledException(Pick("已取消 Nexus 登录。","Nexus sign-in cancelled."),ct);
        }
        catch(Exception) when(job.IsCancellationRequested){throw TimeoutError();}
        catch(Failure){throw;}
        catch { throw Unavailable(); }
        finally { token=null; }
    }

    static async Task<(bool Key,string Value)> Read(IChannel channel,CancellationToken ct)
    {
        byte[] buffer=new byte[MaxMessage];
        try
        {
            int length=0;
            for(int fragments=0;fragments<256;fragments++)
            {
                ct.ThrowIfCancellationRequested();
                var result=await channel.Receive(buffer.AsMemory(length),ct);
                if(result.MessageType==WebSocketMessageType.Close)throw new WebSocketException();
                if(result.MessageType!=WebSocketMessageType.Text||result.Count>buffer.Length-length)throw Invalid();
                length+=result.Count;
                if(result.EndOfMessage)return Parse(buffer.AsMemory(0,length));
                if(length==buffer.Length)throw Invalid();
            }
            throw Invalid();
        }
        finally { CryptographicOperations.ZeroMemory(buffer); }
    }

    static (bool Key,string Value) Parse(ReadOnlyMemory<byte> bytes)
    {
        try
        {
            // JsonDocument decodes string contents lazily, including any unknown fields.
            Utf8.GetCharCount(bytes.Span);
            using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{AllowDuplicateProperties=false,MaxDepth=6});
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object || !root.TryGetProperty("success",out var ok))throw Invalid();
            if(ok.ValueKind==JsonValueKind.False)throw Denied();
            if(ok.ValueKind!=JsonValueKind.True ||
                root.TryGetProperty("error",out var error)&&error.ValueKind!=JsonValueKind.Null ||
                !root.TryGetProperty("data",out var data)||data.ValueKind!=JsonValueKind.Object)throw Invalid();
            bool key=data.TryGetProperty("api_key",out var api);
            if(key==data.TryGetProperty("connection_token",out var token))throw Invalid();
            var field=key?api:token;
            if(field.ValueKind!=JsonValueKind.String || field.GetString() is not { } value)throw Invalid();
            if(key ? !NexusLoginPolicy.ValidKey(value) :
                value.Length is <1 or >2048 || value.Any(c=>c is <'!' or >'~'))throw Invalid();
            return (key,value);
        }
        catch(Exception e) when(e is JsonException or InvalidOperationException or ArgumentException){throw Invalid();}
    }
}
