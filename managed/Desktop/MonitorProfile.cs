using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace CurveWarp.Desktop;

// Resolve the monitor with the largest overlap, including same-DPI moves.
internal static class MonitorProfile
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct Info
    {
        public int Size;
        public int Left,Top,Right,Bottom,WorkLeft,WorkTop,WorkRight,WorkBottom,Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Device;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window,int flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor,ref Info info);
    [DllImport("gdi32.dll",CharSet=CharSet.Unicode)]
    private static extern IntPtr CreateDC(string driver,string device,IntPtr output,IntPtr init);
    [DllImport("gdi32.dll",CharSet=CharSet.Unicode)]
    private static extern bool GetICMProfile(IntPtr dc,ref int size,StringBuilder path);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);

    internal static string Device(IntPtr window)
    {
        var info=new Info { Size=Marshal.SizeOf<Info>() };
        return GetMonitorInfo(MonitorFromWindow(window,2),ref info) ? info.Device : "";
    }

    internal static byte[] Read(string device)
    {
        var dc=device.Length==0 ? IntPtr.Zero : CreateDC("DISPLAY",device,IntPtr.Zero,IntPtr.Zero);
        if (dc==IntPtr.Zero) throw new IOException("Monitor unavailable.");
        try
        {
            int size=32768;
            var path=new StringBuilder(size);
            if (!GetICMProfile(dc,ref size,path)) throw new IOException("Windows returned no monitor profile.");
            var file=new FileInfo(path.ToString());
            if (file.Length>16*1024*1024) throw new IOException("Monitor profile exceeds 16 MiB.");
            return File.ReadAllBytes(file.FullName);
        }
        finally { DeleteDC(dc); }
    }
}
