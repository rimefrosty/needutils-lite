using System.Runtime.InteropServices;

namespace RimeToolsNext.Core.Meter;

/// <summary>IPv4 addresses are kept as the 4 raw network-order bytes read as a little-endian uint.</summary>
internal readonly record struct TcpConnection(uint LocalIp, int LocalPort, uint RemoteIp, int RemotePort);

/// <summary>Asks Windows which TCP connections belong to the game process, so only those are watched.</summary>
internal static class TcpTable
{
    const int AfInet = 2;
    const int TcpTableOwnerPidAll = 5;
    const int StateEstablished = 5;
    const int RowSize = 24; // six DWORDs: state, local addr, local port, remote addr, remote port, pid

    [DllImport("iphlpapi.dll", SetLastError = true)]
    static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int family, int tableClass, uint reserved);

    public static List<TcpConnection> EstablishedFor(int pid)
    {
        var result = new List<TcpConnection>();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var size = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref size, false, AfInet, TcpTableOwnerPidAll, 0);
            if (size <= 0) return result;

            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (GetExtendedTcpTable(buffer, ref size, false, AfInet, TcpTableOwnerPidAll, 0) != 0) continue; // table grew; retry

                var count = Marshal.ReadInt32(buffer);
                for (var i = 0; i < count; i++)
                {
                    var row = buffer + 4 + i * RowSize;
                    if (Marshal.ReadInt32(row, 0) != StateEstablished) continue;
                    if (Marshal.ReadInt32(row, 20) != pid) continue;

                    result.Add(new TcpConnection(
                        (uint)Marshal.ReadInt32(row, 4), Port(Marshal.ReadInt32(row, 8)),
                        (uint)Marshal.ReadInt32(row, 12), Port(Marshal.ReadInt32(row, 16))));
                }
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        return result;
    }

    static int Port(int raw) => ((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF);
}
