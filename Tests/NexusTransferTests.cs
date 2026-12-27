using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Pywel;

// No sockets or user credentials. An in-memory CDN serves synthetic bytes out of order.
internal static class NexusTransferTests
{
    const int Limit=16<<20;
    const string Key="unit-test-token", Tag="\"fixed-version\"";
    static readonly DateTimeOffset Modified=new(2026,1,2,12,0,0,TimeSpan.Zero);

    enum Mode { Premium,DateOnly,Standard,Small,IgnoreRange,RejectRange,ExplicitNone,NoValidator,WeakOnly,WeakDate,RecentDate,
        Ambiguous416,Stale416,RetryAfter416,
        BadRedirect,Truncated,Overrun,BadRange,BadSize,ChangedTag,MissingTag,ChangedDate,FullInsteadOfRange,
        Forbidden,Throttled,DeniedSegment,ThrottledProbe,Cancel,CancelSingle,Existing }

    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("Nexus transfer: "+reason);
    }

    sealed class Uncounted(byte[] bytes,int offset,int count) : MemoryStream(bytes,offset,count,false)
    {
        public override bool CanSeek=>false;
    }

    enum PathKind { Single,Parallel,IgnoreRange,Probe }
    enum WaitAt { Steady,Headers,LastByte,Eof,Cancel }

    // Pace individual body reads independently of the less frequent UI progress events.
    sealed class PacedBody(byte[] data,int start,int length,WaitAt at,CancellationTokenSource user,Action? siblingDone)
        : MemoryStream(data,start,length,false)
    {
        int chunks;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken ct=default)
        {
            long left=Length-Position;
            if(at==WaitAt.Steady&&chunks++<(siblingDone==null?16:24))await Task.Delay(30,ct);
            if(at is WaitAt.LastByte or WaitAt.Cancel)
            {
                if(left==1)
                {
                    if(at==WaitAt.Cancel)user.Cancel();
                    await Task.Delay(Timeout.Infinite,ct);
                }
                if(left>1)buffer=buffer[..(int)Math.Min(buffer.Length,left-1)];
            }
            if(at==WaitAt.Eof&&left==0)await Task.Delay(Timeout.Infinite,ct);
            int read=await base.ReadAsync(buffer,ct);
            if(read==0)siblingDone?.Invoke();
            return read;
        }
    }

    sealed class PacedServer(PathKind path,WaitAt at,byte[] data,int size,CancellationTokenSource user) : HttpMessageHandler
    {
        public bool Reached;
        public int SiblingsDone;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
        {
            if(req.RequestUri!.Host=="api.nexusmods.com")
                return new(HttpStatusCode.OK){Content=JsonContent.Create(new{name="Fixture",is_premium=true})};
            Check(req.RequestUri.Host=="cdn.nexus-cdn.com"&&!req.Headers.Contains("apikey"),"paced CDN headers");
            var range=req.Headers.Range?.Ranges.Single();
            bool single=path is PathKind.Single or PathKind.IgnoreRange;
            int start=single?0:(int)range!.From!.Value;
            int end=single?size-1:(int)range!.To!.Value;
            bool target=single||start==(path==PathKind.Probe?0:1);
            if(target)
            {
                Reached=true;
                if(at==WaitAt.Headers)await Task.Delay(Timeout.Infinite,token);
            }
            var response=new HttpResponseMessage(single?HttpStatusCode.OK:HttpStatusCode.PartialContent);
            if(path==PathKind.Parallel&&start==0)response.Content=new ByteArrayContent(data,0,1);
            else
            {
                // The other ranges stay active while the first one stalls.
                response.Content=new StreamContent(new PacedBody(data,start,end-start+1,target?at:WaitAt.Steady,user,
                    target?null:()=>Interlocked.Increment(ref SiblingsDone)));
            }
            if(!single)
            {
                response.Content.Headers.ContentRange=new(start,end,size);
                response.Headers.ETag=new(Tag);
            }
            return response;
        }
    }

    static async Task CheckIdleTimeouts(string dir,byte[] data)
    {
        foreach(var path in Enum.GetValues<PathKind>())
        foreach(var at in Enum.GetValues<WaitAt>())
        {
            if(path==PathKind.Probe && at is not (WaitAt.Headers or WaitAt.LastByte or WaitAt.Eof))continue;
            if(path==PathKind.IgnoreRange && at!=WaitAt.Steady)continue;
            int size=path==PathKind.Single?2<<20:data.Length;
            string file=Path.Combine(dir,"paced");
            using var user=new CancellationTokenSource();
            using var guard=CancellationTokenSource.CreateLinkedTokenSource(user.Token);
            guard.CancelAfter(TimeSpan.FromSeconds(6));
            var server=new PacedServer(path,at,data,size,user);
            using var client=new NexusClient(server){TransferIdleTimeout=TimeSpan.FromMilliseconds(300)};
            await client.Connect(Key,guard.Token);
            int reports=0;
            var elapsed=System.Diagnostics.Stopwatch.StartNew();
            try
            {
                await client.FetchMod("https://cdn.nexus-cdn.com/paced",file,size,guard.Token,(_,_)=>{
                    reports++;
                    throw new InvalidOperationException("Closed observer");
                });
                Check(at==WaitAt.Steady&&reports>1&&elapsed.Elapsed>client.TransferIdleTimeout&&
                    File.ReadAllBytes(file).AsSpan().SequenceEqual(data.AsSpan(0,size)),"steady stream interrupted or corrupted "+path);
                File.Delete(file);
            }
            catch(OperationCanceledException)
            {
                Check(at!=WaitAt.Steady&&guard.IsCancellationRequested==(at==WaitAt.Cancel)&&
                    user.IsCancellationRequested==(at==WaitAt.Cancel),"unexpected cancellation "+path+" "+at);
                if(at!=WaitAt.Cancel)Check(elapsed.Elapsed>=client.TransferIdleTimeout/2,"premature timeout "+path+" "+at);
                if(path==PathKind.Parallel)Check(server.SiblingsDone==0,"active sibling extended a stalled range "+at);
            }
            Check(server.Reached&&!Directory.EnumerateFileSystemEntries(dir).Any(),"orphaned partial at "+path+" "+at);
        }
    }

    sealed class Server(Mode mode,byte[] data,int size) : HttpMessageHandler
    {
        readonly TaskCompletionSource ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly List<(int From,int To)> Ranges=[];
        public int Issued,Full,Redirects,Pending;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
        {
            var url=req.RequestUri!;
            if(url.Host=="api.nexusmods.com")
            {
                Check(req.Headers.GetValues("apikey").Single()==Key,"missing API key");
                if(url.AbsolutePath=="/v1/users/validate.json")
                    return Json(new{name="Fixture",is_premium=mode is not (Mode.Standard or Mode.CancelSingle)});
                Check(url.AbsolutePath=="/v3/games/crimsondesert/mod-file-versions/314/download-link","wrong API route");
                Issued++;
                return Json(new{data=new{links=new[]{new{url="https://cdn.nexus-cdn.com/test"}}}});
            }
            Check(!req.Headers.Contains("apikey")&&!req.Headers.Contains("Cookie")&&req.Headers.Authorization==null&&
                !url.AbsoluteUri.Contains(Key),"secret sent to CDN");
            Check(url.Scheme=="https"&&url.Host is "cdn.nexus-cdn.com" or "mirror.nexus-cdn.com","unsafe redirect");
            if(req.Headers.Range==null)
            {
                Full++;
                if(url.AbsolutePath=="/tiny")return new(HttpStatusCode.OK){Content=new ByteArrayContent([1])};
                return FullResponse();
            }
            if(url.Host=="cdn.nexus-cdn.com"&&mode is Mode.Premium or Mode.BadRedirect)
            {
                Redirects++;
                return new(HttpStatusCode.Redirect){Headers={Location=new Uri(mode==Mode.Premium?
                    "https://mirror.nexus-cdn.com/archive":"https://cdn.nexus-cdn.com.example.invalid/archive")}};
            }
            Check(req.Headers.Range.Unit=="bytes","range unit");
            var range=req.Headers.Range.Ranges.Single();
            int from=checked((int)range.From!.Value),to=checked((int)range.To!.Value);
            Check(from>=0&&from<=to&&to<size,"out of bounds");
            lock(Ranges)Ranges.Add((from,to));
            bool probe=from==0;
            bool date=mode is Mode.DateOnly or Mode.ChangedDate or Mode.RecentDate;
            if(probe)
            {
                Check(to==0&&req.Headers.IfRange==null,"expected one-byte probe");
                if(mode==Mode.IgnoreRange){Full++;return FullResponse();}
                if(mode is Mode.RejectRange or Mode.Ambiguous416 or Mode.Stale416 or Mode.RetryAfter416)
                {
                    var reject=new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable);
                    if(mode!=Mode.Ambiguous416)reject.Headers.AcceptRanges.Add("none");
                    reject.Content.Headers.ContentRange=new ContentRangeHeaderValue(mode==Mode.Stale416?size-1:size);
                    if(mode==Mode.RetryAfter416)reject.Headers.RetryAfter=new RetryConditionHeaderValue(TimeSpan.FromMinutes(1));
                    return reject;
                }
                if(mode==Mode.Forbidden)return new(HttpStatusCode.Forbidden);
                if(mode==Mode.ThrottledProbe)return new(HttpStatusCode.TooManyRequests);
            }
            else
            {
                Check(date?req.Headers.IfRange?.Date==Modified:req.Headers.IfRange?.EntityTag?.Tag==Tag,"If-Range missing or wrong");
                if(Interlocked.Increment(ref Pending)==4)ready.TrySetResult();
                try
                {
                    // A serial implementation never reaches this barrier. The total must still be four.
                    await ready.Task.WaitAsync(TimeSpan.FromSeconds(5),token);
                    if(mode is Mode.Throttled or Mode.DeniedSegment)
                    {
                        if(from==1)return new(mode==Mode.Throttled?HttpStatusCode.TooManyRequests:HttpStatusCode.Forbidden);
                        await Task.Delay(TimeSpan.FromSeconds(5),token);
                        throw new InvalidOperationException("workers not cancelled after denial");
                    }
                    if(mode==Mode.FullInsteadOfRange)return FullResponse();
                    if(mode==Mode.Premium&&from==1)await Task.Delay(15,token);
                }
                finally { Interlocked.Decrement(ref Pending); }
            }
            var response=new HttpResponseMessage(HttpStatusCode.PartialContent){RequestMessage=req};
            int length=to-from+1;
            response.Content=(!probe && from==1 && mode is Mode.Truncated or Mode.Overrun)?
                new StreamContent(new Uncounted(data,from,length+(mode==Mode.Truncated?-1:1))):new ByteArrayContent(data,from,length);
            response.Content.Headers.ContentRange=new ContentRangeHeaderValue(
                !probe&&mode==Mode.BadRange?from-1:from,to,!probe&&mode==Mode.BadSize?size+1:size);
            if(mode==Mode.ExplicitNone)response.Headers.AcceptRanges.Add("none");
            if(!date&&mode!=Mode.NoValidator&&(probe||mode!=Mode.MissingTag))
                response.Headers.ETag=new(!probe&&mode==Mode.ChangedTag?"\"changed\"":Tag,mode is Mode.WeakOnly or Mode.WeakDate);
            response.Headers.Date=mode==Mode.RecentDate?Modified:Modified.AddHours(1);
            if(mode is not (Mode.NoValidator or Mode.WeakOnly))
                response.Content.Headers.LastModified=!probe&&mode==Mode.ChangedDate?Modified.AddDays(1):Modified;
            return response;
        }
        HttpResponseMessage FullResponse()=>new(HttpStatusCode.OK){Content=new ByteArrayContent(data,0,size)};
        static HttpResponseMessage Json(object value)=>new(HttpStatusCode.OK){Content=JsonContent.Create(value)};
    }

    public static async Task Run(string temp)
    {
        byte[] data=new byte[Limit+38];
        new Random(505).NextBytes(data);
        string dir=Directory.CreateDirectory(Path.Combine(temp,"Nexus transfers")).FullName;
        await CheckIdleTimeouts(dir,data);
        foreach(var mode in Enum.GetValues<Mode>())
        {
            string file=Path.Combine(dir,"download");
            int size=mode switch {Mode.Small=>Limit-1,Mode.DateOnly=>Limit,_=>data.Length};
            var server=new Server(mode,data,size);
            using var client=new NexusClient(server);
            using var cancellation=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await client.Connect(Key,cancellation.Token);
            var release=new NexusClient.Release(14,"9",314,"Test","1.0","main",true,true,"cleared",size,Modified);
            bool fallback=mode is Mode.RejectRange or Mode.ExplicitNone or Mode.NoValidator or Mode.WeakOnly or Mode.WeakDate or Mode.RecentDate;
            bool success=fallback||mode is Mode.Premium or Mode.DateOnly or Mode.Standard or Mode.Small or Mode.IgnoreRange;
            int rangeCount=mode switch
            {
                Mode.Standard or Mode.Small or Mode.CancelSingle or Mode.Existing or Mode.BadRedirect=>0,
                Mode.Ambiguous416 or Mode.Stale416 or Mode.RetryAfter416 or Mode.IgnoreRange or Mode.Forbidden or Mode.ThrottledProbe=>1,
                _=>fallback?1:5
            };
            string expectedMode=rangeCount==5?"parallel":"single";
            if(mode==Mode.Existing)File.WriteAllText(file,"preserve");
            long last=0;
            string? progressError=null;
            void Progress(long n,long total)
            {
                // Observers are isolated from the transfer, so assert any violations after it finishes.
                if(client.TransferMode!=expectedMode)progressError="mode not set before callback";
                if(total!=size||n<=last||n>size)progressError="non-monotonic total";
                last=n;
                if(mode is Mode.Cancel or Mode.CancelSingle)cancellation.Cancel();
                if(n==size && mode is Mode.Premium or Mode.Small)throw new ObjectDisposedException("UI");
            }
            try
            {
                await client.Download(release,null,file,cancellation.Token,Progress);
                Check(success&&last==size&&File.ReadAllBytes(file).AsSpan().SequenceEqual(data.AsSpan(0,size)),"bad output for "+mode);
            }
            catch(NexusClient.AccessError error) when(mode is Mode.Forbidden or Mode.Throttled or Mode.DeniedSegment or Mode.ThrottledProbe
                or Mode.Ambiguous416 or Mode.RetryAfter416)
            {
                Check(error.Status==(mode switch { Mode.Forbidden or Mode.DeniedSegment=>403,
                    Mode.Throttled or Mode.ThrottledProbe=>429,_=>416 }),"access error was lost");
            }
            catch(OperationCanceledException) when(mode is Mode.Cancel or Mode.CancelSingle)
            {
                Check(last>0&&last<size,"cancel did not interrupt transfer");
            }
            catch(InvalidDataException) when(mode is Mode.Stale416 or Mode.BadRedirect or Mode.Truncated or Mode.Overrun or Mode.BadRange or
                Mode.BadSize or Mode.ChangedTag or Mode.MissingTag or Mode.ChangedDate or Mode.FullInsteadOfRange or Mode.Existing){}

            Check(progressError==null,progressError+" for "+mode);
            Check(server.Issued==1&&server.Pending==0,"duplicate download authorization or unfinished worker");
            Check(server.Ranges.Count==rangeCount&&client.TransferMode==expectedMode,"unexpected retry or segmentation for "+mode);
            Check(server.Full==(fallback||mode is Mode.Standard or Mode.Small or Mode.CancelSingle or Mode.IgnoreRange?1:0),
                "wrong single-stream fallback for "+mode);
            if(mode is Mode.Premium or Mode.DateOnly)
            {
                int next=0;
                foreach(var (from,to) in server.Ranges.OrderBy(p=>p.From))
                {
                    Check(from==next,"overlap or missing bytes");
                    next=to+1;
                }
                Check(next==size&&server.Redirects==(mode==Mode.Premium?1:0),"missing bytes or redundant redirects");
            }
            if(mode==Mode.Existing)Check(File.ReadAllText(file)=="preserve","overwrote an existing file");
            else if(!success)Check(last<size&&!File.Exists(file),"failed transfer published a file");
            if(File.Exists(file))File.Delete(file);
            if(mode==Mode.Premium)
            {
                await client.FetchMod("https://cdn.nexus-cdn.com/tiny",file,1,cancellation.Token);
                Check(client.TransferMode=="single"&&File.ReadAllBytes(file) is [1],"transfer mode retained across downloads");
                File.Delete(file);
            }
            Check(!Directory.EnumerateFileSystemEntries(dir).Any(),"orphan download for "+mode);
        }
    }
}
