using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using CDSE.Core.Saves;
using Pywel;

// Every connection below uses the in-memory transport, including retries and errors.
internal static class NexusSsoTests
{
    const string Slug="synthetic-application_2", Secret="synthetic-private-detail", Token=Secret+"-token", Key=Secret+"-key";
    static readonly string Ack=JsonSerializer.Serialize(new{success=true,data=new{connection_token=Token},error=(string?)null});
    static readonly string Granted=JsonSerializer.Serialize(new{success=true,data=new{api_key=Key},error=(string?)null});
    static readonly string Refused=JsonSerializer.Serialize(new{success=false,error=Secret});
    static readonly Frame Close=new([],WebSocketMessageType.Close);
    readonly record struct Frame(byte[] Bytes,WebSocketMessageType Type=WebSocketMessageType.Text,bool Final=true);
    static Frame Text(string s,bool final=true)=>new(Encoding.UTF8.GetBytes(s),Final:final);
    static void Check(bool condition,string hint)
    {
        if(!condition)throw new InvalidOperationException("Nexus SSO: "+hint);
    }

    sealed class Fake(params Frame[] frames) : NexusSso.IChannel
    {
        public Uri? Endpoint;
        public Guid Id;
        public string? Resume;
        public int Protocol,Fields,Reads;
        public bool Closed;
        public bool FailSend,StallConnect;
        public ReadOnlyMemory<byte> Sent,Received;
        public async Task Connect(Uri uri,CancellationToken ct)
        {
            Endpoint=uri;
            if(StallConnect)await Task.Delay(Timeout.Infinite,ct);
        }
        public ValueTask Send(ReadOnlyMemory<byte> payload,CancellationToken ct)
        {
            Sent=payload;
            if(FailSend)throw new IOException(Secret);
            using var hello=JsonDocument.Parse(payload);
            var root=hello.RootElement;
            Fields=root.EnumerateObject().Count();
            Id=root.GetProperty("id").GetGuid();
            Resume=root.GetProperty("token").GetString();
            Protocol=root.GetProperty("protocol").GetInt32();
            return ValueTask.CompletedTask;
        }
        public async ValueTask<ValueWebSocketReceiveResult> Receive(Memory<byte> buffer,CancellationToken ct)
        {
            if(Reads>=frames.Length)await Task.Delay(Timeout.Infinite,ct);
            var frame=frames[Reads++];
            Received=buffer;
            int size=Math.Min(frame.Bytes.Length,buffer.Length);
            frame.Bytes.AsMemory(0,size).CopyTo(buffer);
            return new(size,frame.Type,frame.Final&&size==frame.Bytes.Length);
        }
        public void Dispose(){Closed=true;}
    }

    sealed class Session(params Fake[] sockets)
    {
        public int Opens;
        public List<Uri> Pages=[];
        public Action? OnReady;
        public TimeSpan Limit=TimeSpan.FromSeconds(3), Handshake=TimeSpan.FromSeconds(1), RetryDelay=TimeSpan.Zero;
        public Task<string> Run(CancellationToken ct=default,string slug=Slug)=>NexusSso.AuthorizeAsync(slug,
            uri=>{Pages.Add(uri);OnReady?.Invoke();},ct,()=>sockets[Opens++],Limit,Handshake,RetryDelay);
        public void Verify(int opened,int pages)
        {
            Check(Opens==opened&&Pages.Count==pages,"unexpected retry or authorization prompt");
            foreach(var socket in sockets.Take(Opens))
            {
                Check(socket.Endpoint?.AbsoluteUri=="wss://sso.nexusmods.com/"&&socket.Closed,"unexpected host or socket leak");
                Check(!socket.Sent.Span.ContainsAnyExcept((byte)0)&&!socket.Received.Span.ContainsAnyExcept((byte)0),
                    "credential bytes left in a transport buffer");
            }
            if(pages>0)
                Check(Pages.Single().AbsoluteUri==$"https://www.nexusmods.com/sso?id={sockets[opened-1].Id:D}&application={Slug}"&&
                    NexusLoginPolicy.TrustedPage(Pages.Single().AbsoluteUri),
                    "unexpected website address or exposed credential");
        }
        public async Task<string> Reject(int opened,int pages,CancellationToken ct=default,string slug=Slug)
        {
            try { await Run(ct,slug); }
            catch(Exception e)
            {
                Check(e.InnerException==null&&!e.ToString().Contains(Secret),"exposed a private field or server error");
                Check(ct.IsCancellationRequested?e is OperationCanceledException cancel&&cancel.CancellationToken==ct:
                    e is IOException,"wrong failure type");
                Verify(opened,pages);
                return e.Message;
            }
            throw new InvalidOperationException("Nexus SSO: unexpected grant");
        }
    }

    public static async Task Run()
    {
        foreach(var slug in new string?[]{null,""," ","-example","sample_","a b","a?b","a#b","a&x=y","a/b","a%00","a\r\n","中文",new('a',129)})
            Check(!NexusSso.ValidSlug(slug),"invalid application reference");
        Check(NexusSso.ValidSlug(Slug)&&NexusSso.ValidSlug("a")&&NexusSso.ValidSlug(new('x',128)),"valid application reference");
        await new Session().Reject(0,0,slug:"");

        var socket=new Fake(Text(Ack[..7],false),Text(Ack[7..]),Text(Granted[..12],false),Text(Granted[12..]));
        int atReady=-1;
        var session=new Session(socket){OnReady=()=>atReady=socket.Reads};
        Check(await session.Run()==Key&&atReady==2,"fragmented response or early browser launch");
        Check(socket.Id.Version==4&&socket.Resume==null&&socket.Protocol==2&&socket.Fields==3,"initial handshake");
        session.Verify(1,1);

        var initial=new Fake(Text(Ack),Close);
        var resumed=new Fake(Text(Ack.Replace(Token,Token+"-rotated")),Close);
        var pending=new Fake(Text(Granted));
        session=new(initial,resumed,pending);
        Check(await session.Run()==Key&&initial.Id!=socket.Id&&initial.Id==resumed.Id&&resumed.Id==pending.Id&&
            resumed.Resume==Token&&pending.Resume==Token+"-rotated","resuming an acknowledged request");
        session.Verify(3,1);

        var lost=new Fake(Close);
        var fresh=new Fake(Text(Ack),Text(Granted));
        session=new(lost,fresh);
        Check(await session.Run()==Key&&lost.Id!=fresh.Id&&fresh.Resume==null,"reused an unconfirmed request");
        session.Verify(2,1);

        await new Session(new Fake(Close),new Fake(Close),new Fake(Close)).Reject(3,0);
        await new Session(new Fake{FailSend=true},new Fake{FailSend=true},new Fake{FailSend=true}).Reject(3,0);
        await new Session(new Fake(Text(Ack),Text(Granted))){OnReady=()=>throw new IOException(Secret)}.Reject(1,1);
        bool english=Lang.English;
        try
        {
            Lang.English=false;
            Check((await new Session(new Fake(Text(Refused))).Reject(1,0)).Contains("拒绝"),"Chinese denial");
            Lang.English=true;
            Check((await new Session(new Fake(Text(Ack),Text(Refused))).Reject(1,1)).Contains("refused"),"English denial");
            session=new(new Fake(Text(Ack))){Limit=TimeSpan.FromMilliseconds(100)};
            Check((await session.Reject(1,1)).Contains("timed out"),"authorization deadline");
            session=new(new Fake{StallConnect=true},new Fake(),new Fake()){Handshake=TimeSpan.FromMilliseconds(50)};
            Check((await session.Reject(3,0)).Contains("timed out"),"handshake deadline");
        }
        finally { Lang.English=english; }

        using var cancelled=new CancellationTokenSource();
        await new Session(new Fake(Text(Ack),Text(Granted))){OnReady=cancelled.Cancel}.Reject(1,1,cancelled.Token);
        await new Session().Reject(0,0,cancelled.Token);
        using var waiting=new CancellationTokenSource();
        await new Session(new Fake(Text(Ack))){OnReady=()=>waiting.CancelAfter(50)}.Reject(1,1,waiting.Token);
        using var retry=new CancellationTokenSource();
        await new Session(new Fake(Text(Ack),Close)){OnReady=()=>retry.CancelAfter(50),RetryDelay=TimeSpan.FromSeconds(1)}
            .Reject(1,1,retry.Token);
        foreach(string malformed in new[]{"","[]","null","{}","{"+Secret,Granted,Ack.Replace(Token,""),
            Ack.Replace(Token,"broken\\r\\nvalue"),Ack.Replace(Token,new string('t',2049)),
            Ack.Replace("true","1"),Ack.Replace("true","true,\"success\":true"),Ack.Replace("null","\""+Secret+"\""),
            Ack.Replace("\"connection_token\"","\"api_key\":\""+Key+"\",\"connection_token\"")})
            await new Session(new Fake(Text(malformed))).Reject(1,0);
        foreach(string malformed in new[]{Ack,Granted.Replace(Key,"short"),Granted.Replace(Key,"invalid\\n"+Key),
            Granted.Replace(Key,"https://"+Secret),Granted.Replace(Key,"invalid!"+Key),
            Granted.Replace(Key,new string('k',2049)),Granted.Replace("\""+Key+"\"","null")})
            await new Session(new Fake(Text(Ack),Text(malformed))).Reject(1,1);
        await new Session(new Fake(new Frame([0xff,0xfe]))).Reject(1,0);
        await new Session(new Fake(new Frame([.."{\"extra\":\""u8,0xff,.."\","u8,..Encoding.UTF8.GetBytes(Ack[1..])]))).Reject(1,0);
        await new Session(new Fake(new Frame(Encoding.UTF8.GetBytes(Ack),WebSocketMessageType.Binary))).Reject(1,0);
        await new Session(new Fake(Text(new string(' ',8192),false),Text(new string(' ',8192)+Ack))).Reject(1,0);
        await new Session(new Fake(Enumerable.Repeat(Text("",false),256).ToArray())).Reject(1,0);
    }
}
