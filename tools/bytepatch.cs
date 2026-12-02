using System;
using System.Runtime.InteropServices;

// 用法：bytepatch <pid> <hexVA> <hexbytes> [--verify-only]
class BytePatch
{
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out int read);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out int written);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool VirtualProtectEx(IntPtr h, IntPtr addr, int size, uint newProt, out uint oldProt);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr h);

    static int Main(string[] a)
    {
        int pid = int.Parse(a[0]);
        ulong va = Convert.ToUInt64(a[1].Replace("0x", ""), 16);
        string hs = a[2].Replace(" ", "").Replace("0x", "");
        byte[] want = new byte[hs.Length / 2];
        for (int i = 0; i < want.Length; i++) want[i] = Convert.ToByte(hs.Substring(i * 2, 2), 16);
        bool verifyOnly = a.Length > 3 && a[3] == "--verify-only";

        IntPtr h = OpenProcess(0x1F0FFF, false, pid);
        if (h == IntPtr.Zero) { Console.WriteLine("open failed " + Marshal.GetLastWin32Error()); return 1; }
        byte[] cur = new byte[want.Length];
        int rd;
        ReadProcessMemory(h, (IntPtr)(long)va, cur, cur.Length, out rd);
        Console.WriteLine("before=" + BitConverter.ToString(cur).Replace("-", ""));
        if (verifyOnly) { CloseHandle(h); return 0; }
        uint old;
        VirtualProtectEx(h, (IntPtr)(long)va, want.Length, 0x40, out old);
        int wr;
        bool ok = WriteProcessMemory(h, (IntPtr)(long)va, want, want.Length, out wr);
        VirtualProtectEx(h, (IntPtr)(long)va, want.Length, old, out old);
        byte[] now = new byte[want.Length];
        ReadProcessMemory(h, (IntPtr)(long)va, now, now.Length, out rd);
        Console.WriteLine("after =" + BitConverter.ToString(now).Replace("-", "") + "  ok=" + ok + " wrote=" + wr);
        CloseHandle(h);
        return ok ? 0 : 1;
    }
}
