using System.Runtime.InteropServices;
using System.Text;
using Pywel;
using Credential=Pywel.NexusCredentialStore.Credential;

// Only the test assembly has these factories. Neither accepts a target from the caller.
namespace Pywel
{
    internal sealed partial class NexusCredentialStore
    {
        internal static NexusCredentialStore Simulated(INative memory)=>new(memory,Target);
        internal static NexusCredentialStore NewWindowsFixture()=>new(new Windows(),"Pywel-fixture-"+Guid.NewGuid().ToString("N"));
    }
}

internal static class NexusCredentialStoreTests
{
    const string Expected="PywelEditor/NexusMods/PersonalApiKey";
    const string Synthetic="synthetic-only-Token_42.+/=~";
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("Credential store: "+reason);
    }

    // Imitate CredReadW's single native allocation. No Win32 credential function is used here.
    sealed class Memory : NexusCredentialStore.INative
    {
        public byte[]? Bytes;
        public int ReadError,WriteError,DeleteError,Writes,Allocations,Frees;
        public bool InvalidTarget,MissingBlob,MissingRecord,Throw;
        public uint StoredType=1,StoredPersist=2;
        public bool WellFormed=true,Zeroed=true;

        public int Read(string name,uint type,uint flags,out nint address)
        {
            WellFormed&=name==Expected&&type==1&&flags==0;
            address=0;
            if(Throw)throw new IOException(Synthetic);
            if(ReadError!=0)return ReadError;
            if(MissingRecord)return 0;
            if(Bytes==null)return 1168;
            int size=Marshal.SizeOf<Credential>();
            var target=Encoding.Unicode.GetBytes((InvalidTarget?"unrelated-fixture":name)+"\0");
            address=Marshal.AllocHGlobal(size+target.Length+Bytes.Length);
            var item=new Credential
            {
                TargetName=address+size,Type=StoredType,Persist=StoredPersist,
                Blob=MissingBlob?0:address+size+target.Length,BlobSize=(uint)Bytes.Length
            };
            Marshal.Copy(target,0,item.TargetName,target.Length);
            if(item.Blob!=0&&Bytes.Length>0)Marshal.Copy(Bytes,0,item.Blob,Bytes.Length);
            Marshal.StructureToPtr(item,address,false);
            Allocations++;
            return 0;
        }
        public void Free(nint address)
        {
            try
            {
                var item=Marshal.PtrToStructure<Credential>(address);
                if(item.Blob!=0)
                    for(int i=0;i<item.BlobSize;i++)Zeroed&=Marshal.ReadByte(item.Blob,i)==0;
            }
            finally { Frees++;Marshal.FreeHGlobal(address); }
        }
        public int Write(in Credential item,uint flags)
        {
            Writes++;
            WellFormed&=Marshal.PtrToStringUni(item.TargetName)==Expected&&item.Type==1&&item.Persist==2&&
                item.Flags==0&&flags==0&&item.Blob!=0&&item.BlobSize is >=12 and <=2048&&
                item.Comment==0&&item.Attributes==0&&item.AttributeCount==0&&item.TargetAlias==0&&item.UserName==0;
            if(Throw)throw new IOException(Synthetic);
            if(WriteError!=0)return WriteError;
            Bytes=new byte[item.BlobSize];
            Marshal.Copy(item.Blob,Bytes,0,Bytes.Length);
            return 0;
        }
        public int Delete(string name,uint type,uint flags)
        {
            WellFormed&=name==Expected&&type==1&&flags==0;
            if(Throw)throw new IOException(Synthetic);
            if(DeleteError!=0)return DeleteError;
            if(Bytes==null)return 1168;
            Array.Clear(Bytes);
            Bytes=null;
            return 0;
        }
    }

    static void Denied(Action operation)
    {
        try { operation(); }
        catch(IOException e)
        {
            Check(e.InnerException==null&&!e.ToString().Contains(Synthetic)&&!e.Message.Contains(Expected),
                "unexpected credential or native exception details");
            return;
        }
        throw new InvalidOperationException("Credential store: accepted an invalid record or failed native operation");
    }

    public static void Run()
    {
        bool x64=IntPtr.Size==8;
        Check(Marshal.SizeOf<Credential>()==(x64?80:52)&&
              Marshal.OffsetOf<Credential>(nameof(Credential.BlobSize))==(x64?32:24)&&
              Marshal.OffsetOf<Credential>(nameof(Credential.Blob))==(x64?40:28)&&
              Marshal.OffsetOf<Credential>(nameof(Credential.Persist))==(x64?48:32),"CREDENTIALW layout mismatch");
        var memory=new Memory();
        INexusCredentialStore store=NexusCredentialStore.Simulated(memory);
        Check(store.Read()==null,"missing credential");
        store.Delete();
        foreach(string value in new[]{new string('a',12),Synthetic,new string('x',2048)})
        {
            store.Save(value);
            Check(memory.Bytes!.AsSpan().SequenceEqual(Encoding.ASCII.GetBytes(value))&&store.Read()==value,
                "ASCII bytes or length changed");
        }
        foreach(string value in new[]{"",new string('a',11),new string('z',2049),Synthetic+"\0",Synthetic+"\r\n",
            " "+Synthetic,Synthetic+" ",Synthetic+"é","https://"+Synthetic,new string('_',25)})
            Denied(()=>store.Save(value));
        Check(memory.Writes==3&&store.Read()==new string('x',2048),"invalid key changed stored data");
        store.Delete();
        store.Delete();
        Check(store.Read()==null,"idempotent delete");

        foreach(byte[] invalid in new byte[][]{[],[1],Encoding.UTF8.GetBytes(Synthetic+"\u00e9"),
            Encoding.ASCII.GetBytes(Synthetic+"\0"),Encoding.Unicode.GetBytes(Synthetic),
            Encoding.ASCII.GetBytes(new string('a',2049)),new byte[2560]})
        {
            memory.Bytes=invalid;
            Denied(()=>store.Read());
        }
        memory.Bytes=Encoding.ASCII.GetBytes(Synthetic);
        memory.InvalidTarget=true;Denied(()=>store.Read());memory.InvalidTarget=false;
        memory.StoredType=2;Denied(()=>store.Read());memory.StoredType=1;
        memory.StoredPersist=3;Denied(()=>store.Read());memory.StoredPersist=2;
        memory.MissingBlob=true;Denied(()=>store.Read());memory.MissingBlob=false;
        memory.MissingRecord=true;Denied(()=>store.Read());memory.MissingRecord=false;
        memory.ReadError=5;memory.WriteError=1168;memory.DeleteError=1312;
        Denied(()=>store.Read());Denied(()=>store.Save(Synthetic));Denied(store.Delete);
        memory.Throw=true;
        Denied(()=>store.Read());Denied(()=>store.Save(Synthetic));Denied(store.Delete);
        Check(memory.WellFormed&&memory.Zeroed&&memory.Allocations==memory.Frees,"target, persistence, wipe or free");
    }

    // Explicitly invoked Windows-only smoke test. Run() never touches Credential Manager.
    public static void WindowsRoundTrip()
    {
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
        var fixture=NexusCredentialStore.NewWindowsFixture();
        string value="synthetic-"+Guid.NewGuid().ToString("N");
        Check(fixture.Read()==null,"fixture name collision");
        bool created=false;
        try
        {
            fixture.Save(value);
            created=true;
            Check(fixture.Read()==value,"Windows round trip");
            string replacement=new('x',2048);
            fixture.Save(replacement);
            Check(fixture.Read()==replacement,"Windows replacement");
        }
        finally { if(created)fixture.Delete(); }
        Check(fixture.Read()==null,"fixture cleanup");
    }
}
