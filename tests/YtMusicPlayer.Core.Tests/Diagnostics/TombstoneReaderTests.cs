using System.Text;
using YtMusicPlayer.Core.Diagnostics;

namespace YtMusicPlayer.Core.Tests.Diagnostics;

public sealed class TombstoneReaderTests
{
    [Fact]
    public void Read_ShowsTheSignalTheCrashedThreadAndTheLog()
    {
        var signal = Message(
            Varint(1, 11), Text(2, "SIGSEGV"), Varint(3, 1), Text(4, "SEGV_MAPERR"),
            Varint(8, 1), Varint(9, 0x10));

        var crashedThread = Message(
            Varint(1, 200), Text(2, "glide-source-th"),
            Bytes(3, Message(Text(1, "pc"), Varint(2, 0xabc))),
            Bytes(4, Message(Varint(1, 0x1234), Text(4, "mono_gc_collect"), Varint(5, 8), Text(6, "/data/app/libmonosgen-2.0.so"))),
            Bytes(4, Message(Varint(1, 0x5678), Text(6, "/system/lib64/libc.so"))));
        var mainThread = Message(
            Varint(1, 100), Text(2, "ytmusicplayer"),
            Bytes(4, Message(Varint(1, 0x42), Text(4, "android::Looper::pollOnce"), Text(6, "/system/lib64/libutils.so"))));
        var idleThread = Message(
            Varint(1, 300), Text(2, "RenderThread"),
            Bytes(4, Message(Varint(1, 1), Text(4, "syscall"), Text(6, "libc.so"))));

        var log = Message(
            Text(1, "buffer"),
            Bytes(2, Message(Text(1, "11-28 21:49:02.800"), Varint(3, 200), Varint(4, 6), Text(5, "mono-rt"), Text(6, "Got a SIGSEGV while executing native code\n"))));

        var tombstone = Message(
            Text(2, "fingerprint"),
            Varint(5, 100),
            Varint(6, 200),
            Bytes(10, signal),
            Bytes(15, Message(Text(1, "null pointer dereference"))),
            Bytes(16, Message(Varint(1, 100), Bytes(2, mainThread))),
            Bytes(16, Message(Varint(1, 200), Bytes(2, crashedThread))),
            Bytes(16, Message(Varint(1, 300), Bytes(2, idleThread))),
            Bytes(17, Message(Varint(1, 0x7000), Varint(2, 0x8000), Varint(4, 1), Text(7, "/system/lib64/libc.so"))),
            Bytes(18, log));

        var text = TombstoneReader.Read(tombstone);

        Assert.NotNull(text);
        Assert.Contains("Signal 11 (SIGSEGV), code 1 (SEGV_MAPERR), fault address 0x10", text);
        Assert.Contains("in no mapping", text);
        Assert.Contains("Cause: null pointer dereference", text);
        Assert.Contains("crashed thread 200 \"glide-source-th\"", text);
        Assert.Contains("pc 0x0000000000001234".Replace("0x", string.Empty, StringComparison.Ordinal), text);
        Assert.Contains("libmonosgen-2.0.so (mono_gc_collect+8)", text);
        Assert.Contains("pc 0xabc", text);
        Assert.Contains("--- Main thread 100 \"ytmusicplayer\" ---", text);
        Assert.Contains("android::Looper::pollOnce", text);
        Assert.Contains("300 \"RenderThread\": syscall", text);
        Assert.Contains("200 E mono-rt: Got a SIGSEGV while executing native code", text);

        // The crashed thread comes before the main thread.
        Assert.True(text.IndexOf("mono_gc_collect", StringComparison.Ordinal) < text.IndexOf("pollOnce", StringComparison.Ordinal));
    }

    [Fact]
    public void Read_ReturnsNullForBytesThatAreNoTombstone()
    {
        Assert.Null(TombstoneReader.Read(Encoding.ASCII.GetBytes("----- pid 123 at 2026 -----\nnot protobuf")));
        Assert.Null(TombstoneReader.Read([]));
    }

    // ---- A tiny protobuf writer -------------------------------------------------------------

    private static byte[] Message(params byte[][] fields) => fields.SelectMany(f => f).ToArray();

    private static byte[] Varint(int field, ulong value) => [.. Raw((ulong)(field << 3)), .. Raw(value)];

    private static byte[] Text(int field, string value) => Bytes(field, Encoding.UTF8.GetBytes(value));

    private static byte[] Bytes(int field, byte[] value) => [.. Raw((ulong)((field << 3) | 2)), .. Raw((ulong)value.Length), .. value];

    private static byte[] Raw(ulong value)
    {
        var bytes = new List<byte>();
        do
        {
            var b = (byte)(value & 0x7F);
            value >>= 7;
            bytes.Add(value == 0 ? b : (byte)(b | 0x80));
        }
        while (value != 0);

        return [.. bytes];
    }
}
