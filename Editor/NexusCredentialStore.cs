using System.Runtime.InteropServices;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal interface INexusCredentialStore
{
    string? Read();
    void Save(string key);
    void Delete();
}

// Only the signed-in Windows user's local generic credential. The production constructor
// has no configurable target, and the native wrapper has no enumeration capability.
internal sealed partial class NexusCredentialStore : INexusCredentialStore
{
    const string Target="PywelEditor/NexusMods/PersonalApiKey";
    const uint Generic=1, LocalMachine=2;
    const int NotFound=1168;
    static readonly byte[] Zeros=new byte[5*512]; // CRED_MAX_CREDENTIAL_BLOB_SIZE
    readonly string target;
    readonly INative native;

    internal NexusCredentialStore():this(new Windows(),Target) { }
    NexusCredentialStore(INative native,string target)
    {
        this.native=native;
        this.target=target;
    }

    // Use a blittable CREDENTIALW so the marshaller never copies the secret as a string.
    [StructLayout(LayoutKind.Sequential)]
    internal struct Credential
    {
        internal uint Flags,Type;
        internal nint TargetName,Comment;
        internal System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        internal uint BlobSize;
        internal nint Blob;
        internal uint Persist,AttributeCount;
        internal nint Attributes,TargetAlias,UserName;
    }

    internal interface INative
    {
        int Read(string name,uint type,uint flags,out nint credential);
        int Write(in Credential credential,uint flags);
        int Delete(string name,uint type,uint flags);
        void Free(nint credential);
    }

    sealed class Windows : INative
    {
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("advapi32.dll",ExactSpelling=true,SetLastError=true,CharSet=CharSet.Unicode)]
        static extern bool CredReadW(string name,uint type,uint flags,out nint credential);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("advapi32.dll",ExactSpelling=true,SetLastError=true)]
        static extern bool CredWriteW(in Credential credential,uint flags);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("advapi32.dll",ExactSpelling=true,SetLastError=true,CharSet=CharSet.Unicode)]
        static extern bool CredDeleteW(string name,uint type,uint flags);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("advapi32.dll",ExactSpelling=true)]
        static extern void CredFree(nint credential);

        static int Status(bool ok)=>ok?0:Marshal.GetLastPInvokeError() is >0 and var code?code:-1;
        public int Read(string name,uint type,uint flags,out nint credential)=>
            Status(CredReadW(name,type,flags,out credential));
        public int Write(in Credential credential,uint flags)=>Status(CredWriteW(in credential,flags));
        public int Delete(string name,uint type,uint flags)=>Status(CredDeleteW(name,type,flags));
        public void Free(nint credential)=>CredFree(credential);
    }

    static IOException Failure()=>new(Pick("无法在本机 Windows 凭据管理器中管理 Nexus 密钥。",
        "Cannot access the Nexus key in Windows Credential Manager on this PC."));

    static void Wipe(Credential item)
    {
        // A malformed key can exceed Pywel's key limit but still fit in a Windows blob.
        if(item.Blob!=0 && item.BlobSize>0 && item.BlobSize<=Zeros.Length)
            Marshal.Copy(Zeros,0,item.Blob,(int)item.BlobSize);
    }

    public string? Read()
    {
        try
        {
            int status=native.Read(target,Generic,0,out var address);
            if(status==NotFound)return null;
            if(status!=0||address==0)throw Failure();
            try
            {
                var item=Marshal.PtrToStructure<Credential>(address);
                try
                {
                    if(item.Type!=Generic||item.Persist!=LocalMachine||item.TargetName==0||
                        !target.Equals(Marshal.PtrToStringUni(item.TargetName),StringComparison.OrdinalIgnoreCase)||
                        item.Blob==0||item.BlobSize is 0 or >NexusLoginPolicy.MaxKeyLength)throw Failure();
                    // One byte per character. Do not trim, replace invalid bytes or accept a trailing NUL.
                    string key=string.Create((int)item.BlobSize,item.Blob,static (text,blob)=>{
                        for(int i=0;i<text.Length;i++)text[i]=(char)Marshal.ReadByte(blob,i);
                    });
                    return NexusLoginPolicy.ValidKey(key)?key:throw Failure();
                }
                finally { Wipe(item); }
            }
            finally { native.Free(address); }
        }
        catch { throw Failure(); }
    }

    public void Save(string key)
    {
        if(key==null||!NexusLoginPolicy.ValidKey(key))throw Failure();
        try
        {
            var item=new Credential{Type=Generic,Persist=LocalMachine,BlobSize=(uint)key.Length};
            try
            {
                item.TargetName=Marshal.StringToHGlobalUni(target);
                item.Blob=Marshal.AllocHGlobal(key.Length);
                for(int i=0;i<key.Length;i++)Marshal.WriteByte(item.Blob,i,checked((byte)key[i]));
                if(native.Write(in item,0)!=0)throw Failure();
            }
            finally
            {
                try { Wipe(item); }
                finally
                {
                    Marshal.FreeHGlobal(item.Blob);
                    Marshal.FreeHGlobal(item.TargetName);
                }
            }
        }
        catch { throw Failure(); }
    }

    public void Delete()
    {
        try
        {
            if(native.Delete(target,Generic,0) is not (0 or NotFound))throw Failure();
        }
        catch { throw Failure(); }
    }
}
