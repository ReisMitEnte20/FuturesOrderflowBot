// Nur lesend: listet Datei-Handles eines Prozesses (Pfad + Groesse) und kopiert optional den Inhalt eines
// bereits geloeschten, aber noch offenen Files ueber ein NEU geoeffnetes Lese-Handle (ReOpenFile, eigener Dateizeiger).
// Der fremde Prozess wird nicht veraendert; dupliziert wird nur in den eigenen Prozess.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

public static class HandleRescue
{
    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX
    {
        public IntPtr Object; public IntPtr UniqueProcessId; public IntPtr HandleValue;
        public uint GrantedAccess; public ushort CreatorBackTraceIndex; public ushort ObjectTypeIndex;
        public uint HandleAttributes; public uint Reserved;
    }
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int ret);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DuplicateHandle(IntPtr srcProc, IntPtr src, IntPtr dstProc, out IntPtr dst, uint access, bool inherit, uint options);
    [DllImport("kernel32.dll", SetLastError = true)] static extern uint GetFileType(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern uint GetFinalPathNameByHandle(IntPtr h, StringBuilder sb, uint len, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileSizeEx(IntPtr h, out long size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr ReOpenFile(IntPtr h, uint access, uint share, uint flags);

    const uint PROCESS_DUP_HANDLE = 0x40, DUPLICATE_SAME_ACCESS = 2, GENERIC_READ = 0x80000000, FILE_READ_ATTRIBUTES = 0x80;

    public static string List(int pid, string filter)
    {
        var sb = new StringBuilder();
        IntPtr proc = OpenProcess(PROCESS_DUP_HANDLE, false, pid);
        if (proc == IntPtr.Zero) return "OpenProcess fehlgeschlagen: " + Marshal.GetLastWin32Error();
        try
        {
            int len = 1 << 22; IntPtr buf = IntPtr.Zero; int ret;
            while (true)
            {
                buf = Marshal.AllocHGlobal(len);
                int st = NtQuerySystemInformation(64, buf, len, out ret);
                if (st == unchecked((int)0xC0000004)) { Marshal.FreeHGlobal(buf); len = Math.Max(len * 2, ret + 65536); continue; }
                if (st != 0) { Marshal.FreeHGlobal(buf); return "NtQuerySystemInformation " + st.ToString("X"); }
                break;
            }
            try
            {
                long count = Marshal.ReadIntPtr(buf).ToInt64();
                int size = Marshal.SizeOf(typeof(SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX));
                IntPtr p = buf + IntPtr.Size * 2;
                int files = 0;
                for (long i = 0; i < count; i++, p += size)
                {
                    var e = (SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX)Marshal.PtrToStructure(p, typeof(SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX));
                    if (e.UniqueProcessId.ToInt64() != pid) continue;
                    IntPtr dup;
                    if (!DuplicateHandle(proc, e.HandleValue, GetCurrentProcess(), out dup, 0, false, DUPLICATE_SAME_ACCESS)) continue;
                    try
                    {
                        if (GetFileType(dup) != 1) continue; // nur Datentraeger-Dateien (keine Pipes -> kein Haengen)
                        var name = new StringBuilder(1024);
                        uint n = GetFinalPathNameByHandle(dup, name, 1024, 2 /*VOLUME_NAME_NT*/);
                        string path = n > 0 ? name.ToString() : "(kein Name, Fehler " + Marshal.GetLastWin32Error() + ")";
                        files++;
                        if (filter.Length > 0 && path.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        long sz; GetFileSizeEx(dup, out sz);
                        sb.AppendLine(string.Format("0x{0:X} access=0x{1:X8} size={2} {3}", e.HandleValue.ToInt64(), e.GrantedAccess, sz, path));
                    }
                    finally { CloseHandle(dup); }
                }
                sb.AppendLine("Datei-Handles gesamt: " + files);
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        finally { CloseHandle(proc); }
        return sb.ToString();
    }

    /// Kopiert den Inhalt ueber ein eigenes Lese-Handle (ReOpenFile). Schreibt NUR nach outFile (muss neu sein).
    public static string Copy(int pid, long handleValue, string outFile)
    {
        if (File.Exists(outFile)) return "Ziel existiert bereits: " + outFile;
        IntPtr proc = OpenProcess(PROCESS_DUP_HANDLE, false, pid);
        if (proc == IntPtr.Zero) return "OpenProcess fehlgeschlagen";
        IntPtr dup;
        try
        {
            if (!DuplicateHandle(proc, new IntPtr(handleValue), GetCurrentProcess(), out dup, 0, false, DUPLICATE_SAME_ACCESS))
                return "DuplicateHandle fehlgeschlagen: " + Marshal.GetLastWin32Error();
        }
        finally { CloseHandle(proc); }
        try
        {
            IntPtr r = ReOpenFile(dup, GENERIC_READ, 7 /*Read|Write|Delete*/, 0);
            if (r == new IntPtr(-1)) return "ReOpenFile fehlgeschlagen: " + Marshal.GetLastWin32Error();
            using (var src = new FileStream(new SafeFileHandle(r, true), FileAccess.Read))
            using (var dst = new FileStream(outFile, FileMode.CreateNew, FileAccess.Write))
            {
                src.CopyTo(dst);
                return "kopiert: " + dst.Length + " Bytes -> " + outFile;
            }
        }
        finally { CloseHandle(dup); }
    }
}
