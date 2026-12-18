using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace StartManager.Core;

/// <summary>Shared folders of a network server (what Explorer shows for \\server).</summary>
public static class NetShares
{
    public sealed record Share(string Name, string Remark)
    {
        public string Path(string host) => $@"\\{host}\{Name}";
    }

    /// <summary>"\\server" or "\\server\" (no share part) → host name.</summary>
    public static bool IsServerOnly(string? path, out string host)
    {
        var m = Regex.Match((path ?? "").Trim().Trim('"'), @"^\\\\([^\\/]+)\\?$");
        host = m.Success ? m.Groups[1].Value : "";
        return m.Success;
    }

    /// <summary>Disk shares of the host, admin shares (C$, ADMIN$, IPC$) excluded. Gives up after the timeout.</summary>
    public static List<Share> List(string host, TimeSpan? timeout = null)
    {
        var task = Task.Run(() => Enumerate(host));
        if (!task.Wait(timeout ?? TimeSpan.FromSeconds(8)))
            throw new TimeoutException($"Сервер {host} не ответил.");
        return task.Result;
    }

    static List<Share> Enumerate(string host)
    {
        var result = new List<Share>();
        int resume = 0;
        int rc = NetShareEnum(host, 1, out var buf, -1, out var read, out _, ref resume);
        try
        {
            if (rc != 0 && rc != 234 /*ERROR_MORE_DATA*/)
                throw new InvalidOperationException(rc switch
                {
                    5 => $"Нет доступа к списку папок на {host}.",
                    53 => $"Сервер {host} не найден в сети.",
                    _ => $"Не удалось получить список папок на {host} (код {rc}).",
                });
            int size = Marshal.SizeOf<SHARE_INFO_1>();
            for (int i = 0; i < read; i++)
            {
                var si = Marshal.PtrToStructure<SHARE_INFO_1>(buf + i * size);
                bool special = (si.Type & 0x80000000) != 0;
                if (!special && (si.Type & 0xFF) == 0 /*STYPE_DISKTREE*/ && !si.NetName.EndsWith('$'))
                    result.Add(new Share(si.NetName, si.Remark ?? ""));
            }
        }
        finally { if (buf != IntPtr.Zero) NetApiBufferFree(buf); }
        return result.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHARE_INFO_1
    {
        public string NetName;
        public uint Type;
        public string? Remark;
    }

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    static extern int NetShareEnum(string server, int level, out IntPtr buf, int prefMaxLen, out int entriesRead, out int totalEntries, ref int resume);

    [DllImport("netapi32.dll")]
    static extern int NetApiBufferFree(IntPtr buf);
}
