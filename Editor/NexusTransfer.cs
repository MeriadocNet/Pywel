using System.Net;
using System.Net.Http.Headers;

namespace Pywel;

internal sealed partial class NexusClient
{
    const int SplitThreshold=16<<20, SegmentCount=4;
    internal string? TransferMode {get;private set;}
    internal TimeSpan TransferIdleTimeout {get;init;}=TimeSpan.FromSeconds(90);

    // Per request, not per job. A healthy sibling cannot keep a stalled range alive.
    // Start before the headers arrive and leave the deadline armed through the final EOF read.
    sealed class TransferWatch : IDisposable
    {
        readonly TimeSpan delay;
        readonly CancellationTokenSource timer;
        public CancellationToken Token=>timer.Token;
        public TransferWatch(TimeSpan delay,CancellationToken parent)
        {
            this.delay=delay;
            timer=CancellationTokenSource.CreateLinkedTokenSource(parent);
            timer.CancelAfter(delay);
        }
        public void Advance()
        {
            timer.Token.ThrowIfCancellationRequested();
            timer.CancelAfter(delay);
        }
        public void Dispose()=>timer.Dispose();
    }

    static void NotifyTransfer(Action<long,long>? progress,long written,long size)
    {
        try { progress?.Invoke(written,size); }
        catch(Exception e) { System.Diagnostics.Trace.TraceWarning("Download notification failed: {0}",e.GetType().Name); }
    }

    // Only mod downloads use this path. One API-issued link, one private file and at most four CDN reads.
    internal async Task FetchMod(string link,string output,long size,CancellationToken ct,Action<long,long>? progress=null)
    {
        TransferMode="single";
        bool premium=User?.Premium??throw Error(401);
        if(!Cdn(link)||size is <1 or >ModArchive.MaxDownload)throw BadData();
        string destination=Path.GetFullPath(output);
        string dir=Path.GetDirectoryName(destination)??throw ModFiles.UnsafePath();
        if(!ModFiles.Folder(dir)||Path.Exists(destination))throw ModFiles.UnsafePath();
        string part=Path.Combine(dir,Guid.NewGuid().ToString("N")+".part");
        void Report(long written,long total)
        {
            if(written<total)progress?.Invoke(written,total);
        }
        try
        {
            ct.ThrowIfCancellationRequested();
            if(!premium || size<SplitThreshold || !await TryRanges(link,part,size,ct,Report))
            {
                TransferMode="single";
                await Fetch(link,part,size,Cdn,ct,Report);
            }
            ct.ThrowIfCancellationRequested();
            if(new FileInfo(part).Length!=size)throw BadData();
            File.Move(part,destination,false);
            NotifyTransfer(progress,size,size);
        }
        finally
        {
            if(File.Exists(part))File.Delete(part);
        }
    }

    // Never use Api() here. All redirects are checked again and requests carry no login headers.
    async Task<HttpResponseMessage> RequestRange(string link,long start,long end,RangeConditionHeaderValue? condition,CancellationToken ct)
    {
        for(int redirect=0;redirect<5 && Cdn(link);redirect++)
        {
            ct.ThrowIfCancellationRequested();
            using var request=new HttpRequestMessage(HttpMethod.Get,link);
            request.Headers.Range=new RangeHeaderValue(start,end);
            request.Headers.IfRange=condition;
            request.Headers.AcceptEncoding.ParseAdd("identity, gzip;q=0, deflate;q=0, br;q=0");
            var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if(response.StatusCode is not (HttpStatusCode.MovedPermanently or HttpStatusCode.Redirect or
                HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect))
                return response;
            using(response)
            {
                if(response.Headers.Location is not { } location ||
                    !Uri.TryCreate(new Uri(link),location,out var target))throw BadData();
                link=target.AbsoluteUri;
            }
        }
        throw BadData();
    }

    static void ValidateRange(HttpResponseMessage response,long start,long end,long total)
    {
        if(!response.IsSuccessStatusCode)throw Error((int)response.StatusCode);
        var headers=response.Content.Headers;
        if(response.StatusCode!=HttpStatusCode.PartialContent || headers.ContentRange is not { } range ||
            !range.Unit.Equals("bytes",StringComparison.OrdinalIgnoreCase) || range.From!=start || range.To!=end ||
            range.Length!=total || headers.ContentLength is { } len && len!=end-start+1 ||
            headers.ContentEncoding.Any(s=>!s.Equals("identity",StringComparison.OrdinalIgnoreCase)))throw BadData();
    }

    // A normal 200 is the full archive. Reuse it. Only fall back before any segmented write.
    async Task<bool> TryRanges(string link,string file,long size,CancellationToken ct,Action<long,long> report)
    {
        var first=new byte[1];
        RangeConditionHeaderValue condition;
        using(var watch=new TransferWatch(TransferIdleTimeout,ct))
        using(var probe=await RequestRange(link,0,0,null,watch.Token))
        {
            watch.Advance();
            var headers=probe.Content.Headers;
            if(probe.StatusCode==HttpStatusCode.OK)
            {
                if(headers.ContentRange!=null || headers.ContentLength is { } len && len!=size)throw BadData();
                await using var from=await probe.Content.ReadAsStreamAsync(watch.Token);
                await using var to=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true);
                await CopyLimited(from,to,size,watch.Token,report,watch.Advance);
                return true;
            }
            if(probe.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable)
            {
                // 416 alone does not prove that the server lacks range support. Never retry an
                // ambiguous rejection, a changed object or a response asking us to back off.
                if(probe.Headers.AcceptRanges.Count!=1||!probe.Headers.AcceptRanges.Contains("none",StringComparer.OrdinalIgnoreCase)||
                    probe.Headers.Contains("Retry-After"))throw Error(416);
                if(headers.Contains("Content-Range") && (headers.ContentRange is not { HasRange:false } range ||
                    !range.Unit.Equals("bytes",StringComparison.OrdinalIgnoreCase) || range.Length!=size))throw BadData();
                return false;
            }
            ValidateRange(probe,0,0,size);
            if(probe.Headers.AcceptRanges.Contains("none",StringComparer.OrdinalIgnoreCase))return false;
            await using var body=await probe.Content.ReadAsStreamAsync(watch.Token);
            await body.ReadExactlyAsync(first,watch.Token);
            watch.Advance();
            if(await body.ReadAsync(new byte[1],watch.Token)!=0)throw BadData();
            watch.Token.ThrowIfCancellationRequested();
            // RFC 9110 §§ 8.8.2.2, 13.1.5. A weak entity tag precludes a date-based If-Range.
            // Allow a conservative clock-skew margin for a CDN and its origin.
            if(probe.Headers.ETag is { IsWeak:false } tag && tag.Tag!="*")condition=new(tag);
            else if(!probe.Headers.Contains("ETag")&&headers.LastModified is { } date&&probe.Headers.Date is { } sent&&
                sent-date>=TimeSpan.FromMinutes(1))condition=new(date);
            else return false;
            // Start each worker on the already checked final CDN URL, not the redirection chain.
            if(probe.RequestMessage?.RequestUri is { } origin)link=origin.AbsoluteUri;
        }
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var handle=File.OpenHandle(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,
            FileOptions.Asynchronous|FileOptions.RandomAccess);
        RandomAccess.SetLength(handle,size);
        await RandomAccess.WriteAsync(handle,first,0,ct);
        TransferMode="parallel";
        long written=1,last=0;
        var sync=new object();

        async Task Segment(int index)
        {
            using var watch=new TransferWatch(TransferIdleTimeout,stop.Token);
            var token=watch.Token;
            try
            {
                long start=1+(size-1)*index/SegmentCount, end=(size-1)*(index+1)/SegmentCount;
                using var part=await RequestRange(link,start,end,condition,token);
                ValidateRange(part,start,end,size);
                watch.Advance();
                if(condition.EntityTag is { } tag ? !tag.Equals(part.Headers.ETag) :
                    part.Headers.Contains("ETag")||condition.Date!=part.Content.Headers.LastModified)throw BadData();
                await using var stream=await part.Content.ReadAsStreamAsync(token);
                var buffer=new byte[128<<10];
                long offset=start;
                while(offset<=end)
                {
                    int length=(int)Math.Min(buffer.Length,end-offset+1);
                    int n=await stream.ReadAsync(buffer.AsMemory(0,length),token);
                    if(n<=0||n>length)throw BadData();
                    watch.Advance();
                    await RandomAccess.WriteAsync(handle,buffer.AsMemory(0,n),offset,token);
                    offset+=n;
                    lock(sync)
                    {
                        written+=n;
                        if(written-last>=1<<20){last=written;NotifyTransfer(report,written,size);}
                    }
                }
                if(await stream.ReadAsync(buffer.AsMemory(0,1),token)!=0)throw BadData();
                token.ThrowIfCancellationRequested();
            }
            catch
            {
                // Do not retry an expired link, changed object, denied request or rate-limited transfer.
                stop.Cancel();
                throw;
            }
        }

        await Task.WhenAll(Enumerable.Range(0,SegmentCount).Select(Segment));
        if(written!=size)throw BadData();
        return true;
    }
}
