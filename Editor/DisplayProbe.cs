using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed record VideoCard(int Index, string Name, uint Vendor, uint Device, long MemoryMiB, bool Primary, bool Attached,
    int Width, int Height, int Hertz, int Rtx, int Driver);
internal sealed record DisplayHardware(string Cpu, int Threads, int RamMiB, int Scheduling, VideoCard[] Cards, int Preferred,
    int Width, int Height, int Hertz, bool Dlss, bool FrameGeneration, bool RayReconstruction);

// DXGI reports 64-bit adapter-local memory. Win32_VideoController.AdapterRAM truncates at 4 GiB.
// Do not pool the memory of two GPUs or count shared RAM as VRAM.
internal static class DisplayProbe
{
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct AdapterDesc
    {
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Description;
        public uint Vendor,Device,SubSystem,Revision;
        public nuint VideoMemory,SystemMemory,SharedMemory;
        public long Luid;
        public uint Flags;
    }
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct OutputDesc
    {
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Name;
        public int Left,Top,Right,Bottom,Attached,Rotation;
        public nint Monitor;
    }
    [StructLayout(LayoutKind.Explicit,Size=220)]
    struct DisplayMode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(172)] public int Width;
        [FieldOffset(176)] public int Height;
        [FieldOffset(184)] public int Hz;
    }
    [DllImport("dxgi.dll",ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int CreateDXGIFactory1(in Guid iid,out nint factory);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool EnumDisplaySettingsW(string? device,int mode,ref DisplayMode data);
    [DllImport("kernel32.dll")]
    static extern bool GetPhysicallyInstalledSystemMemory(out ulong kib);
    [StructLayout(LayoutKind.Explicit,Size=64)]
    struct MemoryStatus
    {
        [FieldOffset(0)] public uint Length;
        [FieldOffset(8)] public ulong TotalPhysical;
    }
    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    // If the firmware has no valid SMBIOS table, use Windows' usable physical RAM.
    internal static int SystemRamMiB(bool useFirmware=true)
    {
        if(useFirmware && GetPhysicallyInstalledSystemMemory(out ulong kib) && kib>0)
            return (int)(kib/1024);
        var state=new MemoryStatus{Length=(uint)Marshal.SizeOf<MemoryStatus>()};
        return GlobalMemoryStatusEx(ref state)?(int)(state.TotalPhysical/1048576):0;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Enumerate(nint self,uint index,out nint entry);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetAdapter(nint self,out AdapterDesc data);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetOutput(nint self,out OutputDesc data);
    static T Method<T>(nint ptr,int index) where T:Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(ptr),index*IntPtr.Size));

    static DisplayMode Mode(string? name)
    {
        var mode = new DisplayMode { Size = 220 };
        return EnumDisplaySettingsW(name,-1,ref mode) ? mode : new();
    }
    static int DriverVersion()
    {
        var dll=Path.Combine(Environment.SystemDirectory,"nvapi64.dll");
        if(!File.Exists(dll))return 0;
        var version=FileVersionInfo.GetVersionInfo(dll);
        return (version.FileBuildPart%10)*10000+version.FilePrivatePart;
    }
    internal static int Generation(string model)
    {
        var match=Regex.Match(model,@"\bGeForce\s+RTX\s+(20|30|40|50)\d{2}(?!\d)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        return match.Success?int.Parse(match.Groups[1].Value):0;
    }

    static VideoCard[] Adapters()
    {
        Guid id=new("770aae78-f26f-4dba-a829-253c83d1b387");
        Marshal.ThrowExceptionForHR(CreateDXGIFactory1(in id,out var factory));
        var cards=new List<VideoCard>();
        try
        {
            var enumerate=Method<Enumerate>(factory,12); // IDXGIFactory1::EnumAdapters1
            for(uint i=0;i<32&&enumerate(factory,i,out var adapter)==0;i++)
            {
                try
                {
                    if(Method<GetAdapter>(adapter,10)(adapter,out var d)!=0 || (d.Flags&2)!=0 || d.Vendor==0x1414)continue;
                    bool attached=false,primary=false;
                    var info=new DisplayMode();
                    var outputs=Method<Enumerate>(adapter,7);
                    for(uint j=0;j<32&&outputs(adapter,j,out var output)==0;j++)
                    {
                        try
                        {
                            if(Method<GetOutput>(output,7)(output,out var display)!=0||display.Attached==0) continue;
                            bool main=display.Left==0&&display.Top==0;
                            if(main||!attached)info=Mode(display.Name);
                            attached=true;
                            primary|=main;
                        }
                        finally { Marshal.Release(output); }
                    }
                    string name=d.Description.Trim();
                    if(string.IsNullOrEmpty(name) || d.VideoMemory==0&&!attached)continue;
                    cards.Add(new((int)i,name,d.Vendor,d.Device,(long)(d.VideoMemory/1048576),primary,attached,
                        info.Width,info.Height,info.Hz,d.Vendor==0x10de?Generation(name):0,d.Vendor==0x10de?DriverVersion():0));
                }
                finally { Marshal.Release(adapter); }
            }
        }
        finally { Marshal.Release(factory); }
        // Virtual displays can present another DXGI endpoint of the same adapter.
        // The profile selector offers unique hardware configurations, not a GPU count.
        return cards.OrderByDescending(c=>c.Primary).ThenByDescending(c=>c.Attached)
            .DistinctBy(c=>(c.Name,c.Vendor,c.Device,c.MemoryMiB)).ToArray();
    }

    internal static VideoCard PreferredCard(IEnumerable<VideoCard> cards)=>cards
        .OrderByDescending(c=>c.MemoryMiB>=3072).ThenByDescending(c=>c.Primary)
        .ThenByDescending(c=>c.Attached).ThenByDescending(c=>c.MemoryMiB).First();

    public static DisplayHardware Detect(string bin)
    {
        var cards=Adapters();
        if(cards.Length==0)throw new InvalidOperationException(Pick("未检测到可用的显示适配器。","No usable display adapter detected."));
        var primary=Mode(null);
        var preferred=PreferredCard(cards);
        string cpu=(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString",null)
            as string)?.Trim()??"CPU";
        int scheduling=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\GraphicsDrivers","HwSchMode",null) as int? ?? 0;
        int ram=SystemRamMiB();
        bool Has(string dll)=>File.Exists(Path.Combine(bin,dll));
        return new(cpu,Environment.ProcessorCount,ram,scheduling,cards,preferred.Index,primary.Width,primary.Height,primary.Hz,
            Has("nvngx_dlss.dll")&&Has("sl.dlss.dll"),Has("nvngx_dlssg.dll")&&Has("sl.dlss_g.dll"),Has("nvngx_dlssd.dll")&&Has("sl.dlss_d.dll"));
    }
}
