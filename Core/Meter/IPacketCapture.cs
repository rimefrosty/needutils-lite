namespace RimeToolsNext.Core.Meter;

/// <summary>A source of the game's TCP payload, with counters for the page's diagnostics.</summary>
internal interface IPacketCapture : IDisposable
{
    string Engine { get; }
    long RawPackets { get; }
    long TcpPackets { get; }
    long Segments { get; }
    long Bytes { get; }
    string ConnectionText { get; }
    string ServerTraffic { get; }
    string FlowSummary();
    string Status { get; }
    bool Start(out string error);
}
