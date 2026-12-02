// 常驻补丁器：把 title+0x4DCBC52 处的 5 字节改成跳转到附近的代码洞，
// 代码洞里重做原指令并跳回。不补这一处，游戏会在约 86 秒崩 0x80000003。
//
// 编译：csc /platform:x64 /out:wf4.exe wrapfix4.cs
// 用法：wf4.exe --log wf4.log --sec 1800 0x4DCBC52
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

class WF4
{
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, int pid);
    [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, IntPtr n, out IntPtr got);
    [DllImport("kernel32.dll")] static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, IntPtr n, out IntPtr put);
    [DllImport("kernel32.dll")] static extern IntPtr VirtualAllocEx(IntPtr h, IntPtr addr, IntPtr size, uint type, uint prot);
    [DllImport("kernel32.dll")] static extern bool VirtualProtectEx(IntPtr h, IntPtr addr, IntPtr size, uint prot, out uint old);
    [DllImport("kernel32.dll")] static extern bool FlushInstructionCache(IntPtr h, IntPtr addr, IntPtr size);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("psapi.dll")] static extern bool EnumProcessModules(IntPtr h, IntPtr[] m, uint cb, out uint need);
    [DllImport("psapi.dll")] static extern uint GetModuleBaseName(IntPtr h, IntPtr m, System.Text.StringBuilder n, uint c);

    static ulong ImageBase(IntPtr h)
    {
        IntPtr[] mods = new IntPtr[2048]; uint need;
        if (!EnumProcessModules(h, mods, (uint)(IntPtr.Size * mods.Length), out need)) return 0;
        int n = (int)(need / (uint)IntPtr.Size);
        for (int i = 0; i < n && i < mods.Length; i++)
        {
            var sb = new System.Text.StringBuilder(260);
            GetModuleBaseName(h, mods[i], sb, 260);
            if (sb.ToString().StartsWith("victory-image")) return (ulong)mods[i].ToInt64();
        }
        return 0;
    }

    static IntPtr sitePtr = IntPtr.Zero; static byte[] code = null;

    static bool BuildCode(IntPtr h, ulong baseA, uint rva, out string msg)
    {
        msg = "";
        IntPtr site = (IntPtr)(long)(baseA + rva);
        byte[] old = new byte[5]; IntPtr got;
        if (!ReadProcessMemory(h, site, old, (IntPtr)5, out got)) { msg = "site unreadable"; return false; }
        if (old[0] == 0xE9) { sitePtr = site; return true; }
        if (old[0] != 0x44 || old[1] != 0x39 || old[2] != 0xC3 || old[3] != 0x72)
        { msg = "original bytes mismatch " + BitConverter.ToString(old); return false; }

        IntPtr cave = IntPtr.Zero;
        for (int k = 1; k <= 80 && cave == IntPtr.Zero; k++)
        {
            IntPtr[] cands = { (IntPtr)(long)(baseA + (ulong)k * 0x1000000UL), (IntPtr)(long)(baseA - (ulong)k * 0x1000000UL) };
            foreach (var hint in cands)
            {
                IntPtr c = VirtualAllocEx(h, hint, (IntPtr)0x1000, 0x3000, 0x40);
                if (c != IntPtr.Zero)
                {
                    long d = (long)c.ToInt64() - (long)site.ToInt64();
                    if (d > -0x60000000L && d < 0x60000000L) { cave = c; break; }
                }
            }
        }
        if (cave == IntPtr.Zero) { msg = "no nearby cave"; return false; }

        // cmp ebx,edi ; jae +0x0A ; mov dword [rcx+0x18],0 ; mov ebx,[rcx+0x10] ; jmp back
        byte[] cd = new byte[19];
        cd[0] = 0x3B; cd[1] = 0xDE; cd[2] = 0x73; cd[3] = 0x0A;
        cd[4] = 0xC7; cd[5] = 0x41; cd[6] = 0x18; cd[7] = 0; cd[8] = 0; cd[9] = 0; cd[10] = 0;
        cd[11] = 0x8B; cd[12] = 0x59; cd[13] = 0x10;
        cd[14] = 0xE9;
        long back = (long)(site.ToInt64() + 5) - ((long)cave.ToInt64() + 19);
        byte[] bb = BitConverter.GetBytes((int)back);
        cd[15] = bb[0]; cd[16] = bb[1]; cd[17] = bb[2]; cd[18] = bb[3];
        IntPtr put;
        if (!WriteProcessMemory(h, cave, cd, (IntPtr)cd.Length, out put)) { msg = "cave write failed"; return false; }

        byte[] pt = new byte[5]; pt[0] = 0xE9;
        long fwd = (long)cave.ToInt64() - ((long)site.ToInt64() + 5);
        byte[] fb = BitConverter.GetBytes((int)fwd);
        pt[1] = fb[0]; pt[2] = fb[1]; pt[3] = fb[2]; pt[4] = fb[3];
        msg = "cave=0x" + ((ulong)cave.ToInt64()).ToString("X") + " dist=" + ((long)cave.ToInt64() - (long)site.ToInt64());
        code = pt; sitePtr = site;
        return true;
    }

    static void Main(string[] a)
    {
        string log = null; int seconds = 180; uint rva = 0x4DCBC52;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] == "--log" && i + 1 < a.Length) log = a[++i];
            else if (a[i] == "--sec" && i + 1 < a.Length) seconds = int.Parse(a[++i]);
            else rva = Convert.ToUInt32(a[i], 16);
        }
        var done = new Dictionary<int, bool>();
        var t0 = DateTime.Now;
        Action<string> W = (s) =>
        {
            string line = "[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] " + s;
            Console.WriteLine(line);
            if (log != null) { try { System.IO.File.AppendAllText(log, line + "\n"); } catch { } }
        };
        W("watcher start rva=0x" + rva.ToString("X") + " for " + seconds + "s");
        while ((DateTime.Now - t0).TotalSeconds < seconds)
        {
            System.Diagnostics.Process[] ps;
            try { ps = System.Diagnostics.Process.GetProcessesByName("victory"); } catch { continue; }
            foreach (var p in ps)
            {
                int pid; try { pid = p.Id; } catch { continue; }
                if (done.ContainsKey(pid))
                {
                    if (code != null && sitePtr != IntPtr.Zero)
                    {
                        IntPtr hh = OpenProcess(0x1F0FFF, false, pid);
                        if (hh != IntPtr.Zero)
                        {
                            byte[] cur = new byte[1]; IntPtr g2;
                            if (ReadProcessMemory(hh, sitePtr, cur, (IntPtr)1, out g2) && cur[0] != 0xE9)
                            {
                                IntPtr put2; bool ok2 = WriteProcessMemory(hh, sitePtr, code, (IntPtr)5, out put2);
                                W("pid " + pid + " patch overwritten, reapplied ok=" + ok2);
                            }
                            CloseHandle(hh);
                        }
                    }
                    continue;
                }
                IntPtr h = OpenProcess(0x1F0FFF, false, pid);
                if (h == IntPtr.Zero) continue;
                ulong b = ImageBase(h);
                if (b == 0) { CloseHandle(h); continue; }
                string msg; bool ok = BuildCode(h, b, rva, out msg);
                if (!ok) { W("pid " + pid + " base=0x" + b.ToString("X") + " not ready: " + msg); CloseHandle(h); continue; }
                IntPtr put; uint oldp;
                VirtualProtectEx(h, sitePtr, (IntPtr)5, 0x40, out oldp);
                bool w = WriteProcessMemory(h, sitePtr, code, (IntPtr)5, out put);
                VirtualProtectEx(h, sitePtr, (IntPtr)5, oldp, out oldp);
                FlushInstructionCache(h, sitePtr, (IntPtr)5);
                W("pid " + pid + " base=0x" + b.ToString("X") + " site=0x" + ((ulong)sitePtr.ToInt64()).ToString("X") + " " + msg + " patch ok=" + w);
                done[pid] = true;
                CloseHandle(h);
            }
            Thread.Sleep(2);
        }
        W("watcher end, patched=" + done.Count);
    }
}
