using System.Collections.Concurrent;
using System.Text;

namespace RimeToolsNext;

internal static class AppInfo
{
    public const string Name = "Need Utils";
    public const string Version = "0.1.5";
}

internal static class AppPaths
{
    public static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SpeedUtils");

    public static string Profiles => Path.Combine(Root, "profiles");
    public static string ClientsFile => Path.Combine(Root, "clients.json");
    public static string LogFile => Path.Combine(Root, "app.log");
    public static string LastProfileFile => Path.Combine(Root, "last_profile.txt");

    static bool ensured;

    /// <summary>Creates the data folders and moves an oversized app.log aside. Never throws.</summary>
    public static void Ensure()
    {
        if (ensured) return;
        try
        {
            Directory.CreateDirectory(Root);
            Directory.CreateDirectory(Profiles);
        }
        catch
        {
            return; // not marked ensured, so the next caller tries again
        }
        try
        {
            var fi = new FileInfo(LogFile);
            if (fi.Exists && fi.Length > 1_000_000) File.Move(LogFile, LogFile + ".old", true);
        }
        catch { /* logging must never break startup */ }
        ensured = true;
    }

    /// <summary>Write via temp file + rename so a crash never leaves a half-written config.</summary>
    public static void WriteAtomic(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, content);
        File.Move(tmp, path, true);
    }
}

/// <summary>
/// app.log writer.
/// Routine entries (Info) are queued by callers and moved, in order, to a backlog by one background thread,
/// which writes the backlog about every 2 seconds. Errors are written before Error returns.
/// Lines that cannot be written (disk full, folder missing, file locked) stay in the backlog and are retried.
/// Known limitation: if a write fails partway through a chunk, the bytes that did reach the file stay there, and the
/// retry writes the whole chunk again. So up to one chunk (ChunkChars, plus the length of one line at the chunk's end)
/// can appear twice, and the first copy of a line cut off by the failure can be left as a truncated line.
/// The memory held by the queue and backlog is capped; anything beyond the cap is counted and reported.
/// The file stays open while the app runs. At 1 MB it is closed, moved to app.log.old (replacing it), and reopened.
/// Rotation happens at most once per write pass, so a rotated app.log.old is never replaced within the same pass.
/// Logging never throws into the caller and never logs its own failures.
/// </summary>
internal static class AppLog
{
    const long MaxBytes = 1_000_000;             // rotate app.log at this size
    const int FlushIntervalMs = 2000;
    const int MaxPendingChars = 4_000_000;       // routine text held in queue + backlog (about 8 MB as UTF-16)
    const int ChunkChars = 4 * 1024;             // backlog is written in small chunks: bounds the partial-write duplication (see AppLog docs)
    const int LockTimeoutMs = 1000;
    static readonly TimeSpan RotateRetry = TimeSpan.FromMinutes(5);
    static readonly UTF8Encoding Utf8 = new(false);

    // Only Gate is held while doing file I/O. StartLock is held only while creating the writer thread.
    static readonly object Gate = new();
    static readonly object StartLock = new();
    static readonly ConcurrentQueue<string> pending = new(); // filled by callers, emptied under Gate
    static readonly AutoResetEvent wake = new(false);

    // Guarded by Gate.
    static readonly List<string> backlog = new(); // lines not yet on disk, oldest first
    static FileStream? file;                      // unbuffered, so no hidden buffer can be written twice
    static long fileBytes;
    static DateTime nextRotateAttempt = DateTime.MinValue; // UTC

    // Interlocked.
    static int pendingChars;   // characters in pending + backlog; released when written
    static int droppedCount;   // entries refused because the limit was reached
    static int accepting = 1;  // 0 once Shutdown has begun
    static Thread? worker;     // read with Volatile; written under StartLock

    public static event Action<string>? Message;

    public static void Info(string message) => Write("INFO", message, immediate: false);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex == null ? message : $"{message}: {ex}", immediate: true);

    static void Write(string level, string message, bool immediate)
    {
        var line = $"{DateTime.Now:HH:mm:ss} [{level}] {message}";
        try
        {
            if (immediate) WriteNow(line);
            else if (Volatile.Read(ref accepting) == 1) Enqueue(line);
        }
        catch { /* logging must never break the caller */ }

        try { Message?.Invoke(line); }
        catch { /* a broken subscriber must not break the caller */ }
    }

    static void Enqueue(string line)
    {
        if (!Reserve(line.Length, MaxPendingChars))
        {
            Interlocked.Increment(ref droppedCount);
            return;
        }
        pending.Enqueue(line);
        EnsureWorker();
    }

    /// <summary>Adds the size of a line to the budget if the total stays within the limit.</summary>
    static bool Reserve(int chars, int limit)
    {
        if (Interlocked.Add(ref pendingChars, chars) <= limit) return true;
        Interlocked.Add(ref pendingChars, -chars);
        return false;
    }

    static void EnsureWorker()
    {
        if (Volatile.Read(ref worker) != null) return;
        lock (StartLock)
        {
            if (worker != null) return;
            var thread = new Thread(WriterLoop) { IsBackground = true, Name = "AppLog writer" };
            thread.Start();
            Volatile.Write(ref worker, thread);
        }
    }

    static void WriterLoop()
    {
        while (true)
        {
            wake.WaitOne(FlushIntervalMs);
            // Shutdown does the final drain itself, so the worker never touches the file after it has begun.
            if (Volatile.Read(ref accepting) == 0) return;
            lock (Gate) DrainLocked();
        }
    }

    /// <summary>Errors are written before this returns. They bypass the routine limit but not a hard ceiling.</summary>
    static void WriteNow(string line)
    {
        lock (Gate)
        {
            MovePendingToBacklog(); // keep order: routine lines queued earlier go first
            if (Reserve(line.Length, MaxPendingChars * 2)) backlog.Add(line);
            else Interlocked.Increment(ref droppedCount);

            DrainLocked();
            if (Volatile.Read(ref accepting) == 0) CloseFileQuiet();
        }
    }

    static void MovePendingToBacklog()
    {
        while (pending.TryDequeue(out var line)) backlog.Add(line);
    }

    /// <summary>
    /// Writes the backlog to app.log in chunks. Lines are removed from the backlog only after they were written.
    /// If the disk fails, the unwritten lines stay queued and the next call retries them. Caller holds Gate.
    /// </summary>
    static void DrainLocked()
    {
        try
        {
            MovePendingToBacklog();

            var dropped = Interlocked.Exchange(ref droppedCount, 0);
            if (dropped > 0)
            {
                // The notice goes through the backlog, so it is retried too and is never lost with the count.
                var notice = $"{DateTime.Now:HH:mm:ss} [INFO] {dropped} line(s) dropped: the log was full while app.log could not be written.";
                backlog.Add(notice);
                Interlocked.Add(ref pendingChars, notice.Length);
            }

            if (backlog.Count == 0) return;

            // At most one rotation attempt per pass. Rotating again inside the same pass would replace the
            // app.log.old that was just created, and lose those lines.
            var rotated = RotateIfNeeded();

            if (!EnsureFile()) return; // lines, including any notice, stay in the backlog

            var done = 0;
            long doneChars = 0;
            try
            {
                while (done < backlog.Count)
                {
                    var sb = new StringBuilder();
                    var count = 0;
                    long chars = 0;
                    while (done + count < backlog.Count && sb.Length < ChunkChars)
                    {
                        var line = backlog[done + count];
                        sb.Append(line).Append(Environment.NewLine);
                        chars += line.Length;
                        count++;
                    }

                    var bytes = Utf8.GetBytes(sb.ToString());
                    file!.Write(bytes, 0, bytes.Length);
                    fileBytes += bytes.Length;
                    done += count;
                    doneChars += chars;
                }
            }
            catch
            {
                // Lines before 'done' are on disk. Close the file and keep the rest for the next attempt.
                CloseFileQuiet();
            }

            if (done > 0)
            {
                backlog.RemoveRange(0, done);
                Interlocked.Add(ref pendingChars, -(int)doneChars);
                if (!rotated) RotateIfNeeded();
            }
        }
        catch
        {
            CloseFileQuiet(); // unexpected failure: keep the backlog and try again later
        }
    }

    /// <summary>
    /// Opens app.log for appending if it is not open. Append mode makes Windows write at the end of the file,
    /// so lines from another appender are never overwritten. Caller holds Gate.
    /// </summary>
    static bool EnsureFile()
    {
        if (file != null)
        {
            // If app.log was deleted or moved while it was open, writes would go to a file nobody can see.
            // On Windows that is normally refused by the sharing mode; this check covers platforms that allow it.
            if (File.Exists(AppPaths.LogFile)) return true;
            CloseFileQuiet();
        }
        try
        {
            AppPaths.Ensure();
            // FileShare.ReadWrite lets other programs read or write app.log while it is open.
            // FileShare.Delete is not granted, so a rename or delete by another program fails instead of
            // silently moving our writes into a file nobody reads.
            var stream = new FileStream(AppPaths.LogFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite, bufferSize: 1);
            file = stream;
            fileBytes = stream.Length;
            return true;
        }
        catch
        {
            file = null;
            return false;
        }
    }

    /// <summary>Closes the file. Caller holds Gate. Unbuffered, so closing never writes anything new.</summary>
    static void CloseFileQuiet()
    {
        var f = file;
        file = null;
        try { f?.Dispose(); }
        catch { /* nothing else can be done */ }
    }

    /// <summary>
    /// Moves app.log to app.log.old once it has reached 1 MB. The file is closed before the move. If the move fails
    /// (another program has it open without delete sharing, or the disk is failing), the same file keeps receiving
    /// lines and the next attempt waits 5 minutes. Returns true if a move was attempted in this call. Caller holds Gate.
    /// </summary>
    static bool RotateIfNeeded()
    {
        if (fileBytes < MaxBytes || DateTime.UtcNow < nextRotateAttempt) return false;

        CloseFileQuiet();
        try
        {
            File.Move(AppPaths.LogFile, AppPaths.LogFile + ".old", true);
        }
        catch
        {
            nextRotateAttempt = DateTime.UtcNow + RotateRetry;
        }
        EnsureFile(); // a fresh app.log, or the same file if the move failed
        return true;
    }

    /// <summary>
    /// Stops accepting routine lines, writes the backlog and queue, and closes the file. Call once, after the main
    /// window has closed and no component is still logging. The lock wait is bounded: if a write is stuck, shutdown
    /// returns after about a second and the process exits, which releases the file. The writer never touches the file
    /// without holding Gate, so this cannot close the file under it.
    /// </summary>
    public static void Shutdown()
    {
        if (Interlocked.Exchange(ref accepting, 0) == 0) return;

        wake.Set();
        if (Monitor.TryEnter(Gate, LockTimeoutMs))
        {
            try
            {
                DrainLocked();
                CloseFileQuiet();
            }
            finally
            {
                Monitor.Exit(Gate);
            }
        }
    }
}
