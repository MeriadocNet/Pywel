# Reassemble the six original Windows icon frames from a local installation.
# The executable is mapped as data only. No game code runs.
param([Parameter(Mandatory)][string]$Executable)
$ErrorActionPreference = 'Stop'
if (-not ('Pywel.LocalIcon' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Pywel {
    public static class LocalIcon {
        [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
        static extern IntPtr LoadLibraryExW(string path, IntPtr file, uint flags);
        [DllImport("kernel32.dll")]
        static extern bool FreeLibrary(IntPtr module);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern IntPtr FindResourceW(IntPtr module, IntPtr name, IntPtr type);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern IntPtr LoadResource(IntPtr module, IntPtr resource);
        [DllImport("kernel32.dll")]
        static extern IntPtr LockResource(IntPtr resource);
        [DllImport("kernel32.dll")]
        static extern uint SizeofResource(IntPtr module, IntPtr resource);

        static byte[] Data(IntPtr module, int id, int type) {
            var resource = FindResourceW(module, (IntPtr)id, (IntPtr)type);
            if (resource == IntPtr.Zero) throw new Win32Exception();
            var start = LockResource(LoadResource(module, resource));
            if (start == IntPtr.Zero) throw new Win32Exception();
            uint length = SizeofResource(module, resource);
            if (length == 0 || length > 4 * 1024 * 1024) throw new InvalidDataException();
            var bytes = new byte[length];
            Marshal.Copy(start, bytes, 0, bytes.Length);
            return bytes;
        }

        public static byte[] Read(string path) {
            var module = LoadLibraryExW(path, IntPtr.Zero, 0x22);
            if (module == IntPtr.Zero) throw new Win32Exception();
            try {
                var group = Data(module, 101, 14); // RT_GROUP_ICON
                int count = BitConverter.ToUInt16(group, 4);
                if (count == 0 || count > 32 || group.Length < 6 + 14 * count)
                    throw new InvalidDataException("Invalid icon directory.");
                using (var stream = new MemoryStream())
                using (var writer = new BinaryWriter(stream)) {
                    var frames = new byte[count][];
                    int offset = 6 + 16 * count;
                    writer.Write(group, 0, 6);
                    for (int i = 0; i < count; i++) {
                        int pos = 6 + 14 * i;
                        frames[i] = Data(module, BitConverter.ToUInt16(group, pos + 12), 3);
                        writer.Write(group, pos, 8);
                        writer.Write(frames[i].Length);
                        writer.Write(offset);
                        offset += frames[i].Length;
                    }
                    foreach (var frame in frames) writer.Write(frame);
                    return stream.ToArray();
                }
            } finally { FreeLibrary(module); }
        }
    }
}
'@
}
$icon = [Pywel.LocalIcon]::Read((Resolve-Path -LiteralPath $Executable).Path)
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot '..\ui\CrimsonDesert.ico'), $icon)
