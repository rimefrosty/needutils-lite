using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using RimeToolsNext.Native;

namespace RimeToolsNext.Core;

internal readonly record struct MemoryRegion(long Base, long Size, bool IsImage);

/// <summary>
/// Read-only view of a running game client. Never writes to or injects into the process.
/// </summary>
internal sealed class GameProcess : IDisposable
{
    const uint ProcessVmRead = 0x0010;
    const uint ProcessQueryInformation = 0x0400;
    const uint WritableMask = 0x04 | 0x08 | 0x40 | 0x80; // RW, WRITECOPY, EXEC_RW, EXEC_WRITECOPY

    IntPtr handle;
    IntPtr windowHandle;

    public Process Process { get; }
    public string Name { get; }
    public int Id { get; }
    public bool Is32BitTarget { get; }
    public long ModuleBase { get; }
    public long ModuleSize { get; }

    GameProcess(Process process, IntPtr handle, bool is32Bit)
    {
        Process = process;
        this.handle = handle;
        Is32BitTarget = is32Bit;
        Name = process.ProcessName;
        Id = process.Id;
        try
        {
            var module = process.MainModule;
            if (module != null)
            {
                ModuleBase = module.BaseAddress.ToInt64();
                ModuleSize = module.ModuleMemorySize;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Could not read main module (addresses will be treated as absolute)", ex);
        }
        windowHandle = process.MainWindowHandle;
    }

    /// <summary>Opens a read handle. Takes ownership of <paramref name="process"/>: it is disposed here on failure, and by Dispose on success.</summary>
    public static GameProcess? Open(Process process, out string error)
    {
        error = "";
        var h = NativeMethods.OpenProcess(ProcessVmRead | ProcessQueryInformation, false, process.Id);
        if (h == IntPtr.Zero)
        {
            error = $"Could not open the process (Win32 error {Marshal.GetLastWin32Error()}). " +
                    "Try running RimeTools Next as administrator. Clients protected by anti-cheat block this access.";
            process.Dispose();
            return null;
        }

        var is32 = !Environment.Is64BitOperatingSystem || !NativeMethods.IsWow64Process(h, out var wow) || wow;
        return new GameProcess(process, h, is32);
    }

    public bool HasExited
    {
        get
        {
            try { return Process.HasExited; }
            catch { return true; }
        }
    }

    public bool ContainsModuleAddress(long address) =>
        ModuleBase > 0 && address >= ModuleBase && address < ModuleBase + ModuleSize;

    public IntPtr RefreshWindow()
    {
        try
        {
            Process.Refresh();
            windowHandle = Process.MainWindowHandle;
        }
        catch { /* keep last known handle */ }
        return windowHandle;
    }

    public bool TryRead(long address, byte[] buffer, int length, out int read)
    {
        read = 0;
        if (handle == IntPtr.Zero || length <= 0 || length > buffer.Length) return false;
        var ok = NativeMethods.ReadProcessMemory(handle, (IntPtr)address, buffer, (UIntPtr)(uint)length, out var n);
        read = (int)n.ToUInt32();
        return ok && read == length;
    }

    public uint[]? ReadUInts(long address, int count)
    {
        var bytes = new byte[count * 4];
        if (!TryRead(address, bytes, bytes.Length, out _)) return null;
        var result = new uint[count];
        Buffer.BlockCopy(bytes, 0, result, 0, bytes.Length);
        return result;
    }

    /// <summary>Reads a NUL-terminated single-byte string; null if unreadable, empty, unterminated or containing control bytes.</summary>
    public string? ReadAnsi(long address, int max = 32)
    {
        var buf = new byte[max];
        if (!TryRead(address, buf, max, out _)) return null;
        var len = Array.IndexOf(buf, (byte)0);
        if (len <= 0) return null;
        for (var i = 0; i < len; i++)
            if (buf[i] < 0x20) return null;
        return Encoding.Latin1.GetString(buf, 0, len);
    }

    public IEnumerable<MemoryRegion> EnumerateWritableRegions()
    {
        var max = Is32BitTarget ? 0xFFFF0000L : 0x7FFFFFFF0000L;
        var size = (UIntPtr)Marshal.SizeOf<MemoryBasicInformation>();
        long address = 0x10000;

        while (address < max)
        {
            var queried = NativeMethods.VirtualQueryEx(handle, (IntPtr)address, out var info, size);
            if (queried == UIntPtr.Zero) yield break;

            var regionBase = (long)info.BaseAddress;
            var regionSize = (long)info.RegionSize;
            if (regionSize <= 0) yield break;

            if (info.State == NativeMethods.MemCommit
                && (info.Protect & WritableMask) != 0
                && (info.Protect & NativeMethods.PageGuard) == 0)
            {
                yield return new MemoryRegion(regionBase, regionSize, info.Type == NativeMethods.MemImage);
            }

            var next = regionBase + regionSize;
            if (next <= address) yield break;
            address = next;
        }
    }

    public void Dispose()
    {
        if (handle != IntPtr.Zero)
        {
            NativeMethods.CloseHandle(handle);
            handle = IntPtr.Zero;
        }
        Process.Dispose();
    }
}
