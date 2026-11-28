using System.Globalization;
using System.Text;

namespace YtMusicPlayer.Core.Diagnostics;

/// <summary>
/// Turns an Android tombstone - the report Android keeps for a native crash, in protobuf form
/// (system/core/debuggerd/proto/tombstone.proto) - into text: the signal and the address it hit,
/// the crashed thread's stack, the main thread's stack, a line per other thread and the app's last
/// log lines. Only the fields worth reading are decoded; everything else is skipped.
/// </summary>
public static class TombstoneReader
{
    /// <summary>The report as text, or null when the bytes are not a tombstone.</summary>
    public static string? Read(ReadOnlySpan<byte> bytes, int logLines = 200)
    {
        Tombstone tombstone;
        try
        {
            tombstone = ParseTombstone(bytes);
        }
        catch (FormatException)
        {
            return null;
        }

        if (tombstone.Signal is null && tombstone.Threads.Count == 0)
        {
            return null;
        }

        return Format(tombstone, logLines);
    }

    private static string Format(Tombstone t, int logLines)
    {
        var text = new StringBuilder();
        void Line(string line) => text.AppendLine(line);

        if (t.Signal is { } signal)
        {
            var fault = signal.HasFaultAddress ? Hex(signal.FaultAddress) : "none";
            Line(Inv($"Signal {signal.Number} ({signal.Name}), code {signal.Code} ({signal.CodeName}), fault address {fault}"));
            if (signal.HasSender)
            {
                Line(Inv($"Sent by pid {signal.SenderPid}, uid {signal.SenderUid}"));
            }

            if (signal.HasFaultAddress)
            {
                var mapping = t.Mappings.FirstOrDefault(m => signal.FaultAddress >= m.Begin && signal.FaultAddress < m.End);
                Line(mapping is null
                    ? "Fault address is in no mapping (unmapped memory)"
                    : Inv($"Fault address is in {Hex(mapping.Begin)}-{Hex(mapping.End)} {mapping.Access} {mapping.Name}"));
            }
        }

        if (!string.IsNullOrEmpty(t.AbortMessage))
        {
            Line("Abort message: " + t.AbortMessage);
        }

        foreach (var cause in t.Causes)
        {
            Line("Cause: " + cause);
        }

        t.Threads.TryGetValue(t.Tid, out var crashed);
        Line(Inv($"Process {t.Pid}, crashed thread {t.Tid} \"{crashed?.Name}\""));
        Line(string.Empty);

        if (crashed is not null)
        {
            Line(Inv($"--- Crashed thread {crashed.Id} \"{crashed.Name}\" ---"));
            WriteThread(text, crashed, maxFrames: 64, registers: true);
            Line(string.Empty);
        }

        if (t.Tid != t.Pid && t.Threads.TryGetValue(t.Pid, out var main))
        {
            Line(Inv($"--- Main thread {main.Id} \"{main.Name}\" ---"));
            WriteThread(text, main, maxFrames: 40, registers: false);
            Line(string.Empty);
        }

        var others = t.Threads.Values.Where(th => th.Id != t.Tid && th.Id != t.Pid).OrderBy(th => th.Id).ToList();
        if (others.Count > 0)
        {
            Line("--- Other threads (top frames) ---");
            foreach (var thread in others)
            {
                var top = thread.Frames.Take(4).Select(f => f.Function is { Length: > 0 } fn ? fn : ShortFile(f.File));
                Line(Inv($"{thread.Id} \"{thread.Name}\": {string.Join(" < ", top)}"));
            }

            Line(string.Empty);
        }

        var logs = t.Logs.TakeLast(logLines).ToList();
        if (logs.Count > 0)
        {
            Line(Inv($"--- Log (last {logs.Count} lines) ---"));
            foreach (var log in logs)
            {
                Line(Inv($"{log.Timestamp} {log.Tid} {Priority(log.Priority)} {log.Tag}: {log.Message.TrimEnd()}"));
            }
        }

        return text.ToString();
    }

    private static void WriteThread(StringBuilder text, ThreadInfo thread, int maxFrames, bool registers)
    {
        foreach (var note in thread.Notes)
        {
            text.AppendLine("  note: " + note);
        }

        if (registers && thread.Registers.Count > 0)
        {
            var wanted = thread.Registers.Where(r => r.Name is "pc" or "lr" or "sp" or "x0" or "x1" or "x2" or "x8" or "x16" or "x30");
            text.AppendLine("  " + string.Join("  ", wanted.Select(r => r.Name + " " + Hex(r.Value))));
        }

        var index = 0;
        foreach (var frame in thread.Frames.Take(maxFrames))
        {
            var function = frame.Function is { Length: > 0 } fn ? Inv($" ({fn}+{frame.FunctionOffset})") : string.Empty;
            text.AppendLine(Inv($"  #{index:00} pc {frame.RelPc:x16}  {frame.File}{function}"));
            index++;
        }

        if (thread.Frames.Count > maxFrames)
        {
            text.AppendLine(Inv($"  ... {thread.Frames.Count - maxFrames} more frames"));
        }
    }

    private static string ShortFile(string file) => file.Length == 0 ? "?" : file[(file.LastIndexOf('/') + 1)..];

    private static string Priority(uint priority) => priority switch
    {
        2 => "V",
        3 => "D",
        4 => "I",
        5 => "W",
        6 => "E",
        7 => "F",
        _ => priority.ToString(CultureInfo.InvariantCulture),
    };

    private static string Hex(ulong value) => "0x" + value.ToString("x", CultureInfo.InvariantCulture);

    private static string Inv(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    // ---- Decoding -------------------------------------------------------------------------

    private static Tombstone ParseTombstone(ReadOnlySpan<byte> bytes)
    {
        var t = new Tombstone();
        var reader = new ProtoReader(bytes);
        while (reader.Next(out var field, out var wire))
        {
            switch (field)
            {
                case 5 when wire == 0: t.Pid = (int)reader.Varint(); break;
                case 6 when wire == 0: t.Tid = (int)reader.Varint(); break;
                case 10 when wire == 2: t.Signal = ParseSignal(reader.Bytes()); break;
                case 14 when wire == 2: t.AbortMessage = reader.String(); break;
                case 15 when wire == 2: t.Causes.Add(ParseCause(reader.Bytes())); break;
                case 16 when wire == 2:
                    var thread = ParseThreadEntry(reader.Bytes());
                    if (thread is not null)
                    {
                        t.Threads[thread.Id] = thread;
                    }

                    break;
                case 17 when wire == 2: t.Mappings.Add(ParseMapping(reader.Bytes())); break;
                case 18 when wire == 2: ParseLogBuffer(reader.Bytes(), t.Logs); break;
                default: reader.Skip(wire); break;
            }
        }

        return t;
    }

    private static SignalInfo ParseSignal(ReadOnlySpan<byte> bytes)
    {
        var s = new SignalInfo();
        var reader = new ProtoReader(bytes);
        while (reader.Next(out var field, out var wire))
        {
            switch (field)
            {
                case 1 when wire == 0: s.Number = (int)reader.Varint(); break;
                case 2 when wire == 2: s.Name = reader.String(); break;
                case 3 when wire == 0: s.Code = (int)reader.Varint(); break;
                case 4 when wire == 2: s.CodeName = reader.String(); break;
                case 5 when wire == 0: s.HasSender = reader.Varint() != 0; break;
                case 6 when wire == 0: s.SenderUid = (int)reader.Varint(); break;
                case 7 when wire == 0: s.SenderPid = (int)reader.Varint(); break;
                case 8 when wire == 0: s.HasFaultAddress = reader.Varint() != 0; break;
                case 9 when wire == 0: s.FaultAddress = reader.Varint(); break;
                default: reader.Skip(wire); break;
            }
        }

        return s;
    }

    private static string ParseCause(ReadOnlySpan<byte> bytes)
    {
        var reader = new ProtoReader(bytes);
        var text = string.Empty;
        while (reader.Next(out var field, out var wire))
        {
            if (field == 1 && wire == 2)
            {
                text = reader.String();
            }
            else
            {
                reader.Skip(wire);
            }
        }

        return text;
    }

    // A map<uint32, Thread> entry: key = 1, value = 2.
    private static ThreadInfo? ParseThreadEntry(ReadOnlySpan<byte> bytes)
    {
        var reader = new ProtoReader(bytes);
        ThreadInfo? thread = null;
        while (reader.Next(out var field, out var wire))
        {
            if (field == 2 && wire == 2)
            {
                thread = ParseThread(reader.Bytes());
            }
            else
            {
                reader.Skip(wire);
            }
        }

        return thread;
    }

    private static ThreadInfo ParseThread(ReadOnlySpan<byte> bytes)
    {
        var th = new ThreadInfo();
        var reader = new ProtoReader(bytes);
        while (reader.Next(out var field, out var wire))
        {
            switch (field)
            {
                case 1 when wire == 0: th.Id = (int)reader.Varint(); break;
                case 2 when wire == 2: th.Name = reader.String(); break;
                case 3 when wire == 2: th.Registers.Add(ParseRegister(reader.Bytes())); break;
                case 4 when wire == 2: th.Frames.Add(ParseFrame(reader.Bytes())); break;
                case 7 when wire == 2: th.Notes.Add(reader.String()); break;
                default: reader.Skip(wire); break;
            }
        }

        return th;
    }

    private static (string Name, ulong Value) ParseRegister(ReadOnlySpan<byte> bytes)
    {
        var reader = new ProtoReader(bytes);
        var name = string.Empty;
        ulong value = 0;
        while (reader.Next(out var field, out var wire))
        {
            switch (field)
            {
                case 1 when wire == 2: name = reader.String(); break;
                case 2 when wire == 0: value = reader.Varint(); break;
                default: reader.Skip(wire); break;
            }
        }

        return (name, value);
    }

    private static Frame ParseFrame(ReadOnlySpan<byte> bytes)
    {
        var f = new Frame();
        var reader = new ProtoReader(bytes);
        while (reader.Next(out var field, out var wire))
        {
            switch (field)
            {
                case 1 when wire == 0: f.RelPc = reader.Varint(); break;
                case 4 when wire == 2: f.Function = reader.String(); break;
                case 5 when wire == 0: f.FunctionOffset = reader.Varint(); break;
                case 6 when wire == 2: f.File = reader.String(); break;
                default: reader.Skip(wire); break;
            }
        }

        return f;
    }

    private static Mapping ParseMapping(ReadOnlySpan<byte> bytes)
    {
        var m = new Mapping();
        var reader = new ProtoReader(bytes);
        bool read = false, write = false, execute = false;
        while (reader.Next(out var field, out var wire))
        {
            switch (field)
            {
                case 1 when wire == 0: m.Begin = reader.Varint(); break;
                case 2 when wire == 0: m.End = reader.Varint(); break;
                case 4 when wire == 0: read = reader.Varint() != 0; break;
                case 5 when wire == 0: write = reader.Varint() != 0; break;
                case 6 when wire == 0: execute = reader.Varint() != 0; break;
                case 7 when wire == 2: m.Name = reader.String(); break;
                default: reader.Skip(wire); break;
            }
        }

        m.Access = (read ? "r" : "-") + (write ? "w" : "-") + (execute ? "x" : "-");
        return m;
    }

    private static void ParseLogBuffer(ReadOnlySpan<byte> bytes, List<LogLine> into)
    {
        var reader = new ProtoReader(bytes);
        while (reader.Next(out var field, out var wire))
        {
            if (field == 2 && wire == 2)
            {
                into.Add(ParseLog(reader.Bytes()));
            }
            else
            {
                reader.Skip(wire);
            }
        }
    }

    private static LogLine ParseLog(ReadOnlySpan<byte> bytes)
    {
        var log = new LogLine();
        var reader = new ProtoReader(bytes);
        while (reader.Next(out var field, out var wire))
        {
            switch (field)
            {
                case 1 when wire == 2: log.Timestamp = reader.String(); break;
                case 3 when wire == 0: log.Tid = (uint)reader.Varint(); break;
                case 4 when wire == 0: log.Priority = (uint)reader.Varint(); break;
                case 5 when wire == 2: log.Tag = reader.String(); break;
                case 6 when wire == 2: log.Message = reader.String(); break;
                default: reader.Skip(wire); break;
            }
        }

        return log;
    }

    private sealed class Tombstone
    {
        public int Pid { get; set; }
        public int Tid { get; set; }
        public SignalInfo? Signal { get; set; }
        public string AbortMessage { get; set; } = string.Empty;
        public List<string> Causes { get; } = [];
        public Dictionary<int, ThreadInfo> Threads { get; } = [];
        public List<Mapping> Mappings { get; } = [];
        public List<LogLine> Logs { get; } = [];
    }

    private sealed class SignalInfo
    {
        public int Number { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Code { get; set; }
        public string CodeName { get; set; } = string.Empty;
        public bool HasSender { get; set; }
        public int SenderUid { get; set; }
        public int SenderPid { get; set; }
        public bool HasFaultAddress { get; set; }
        public ulong FaultAddress { get; set; }
    }

    private sealed class ThreadInfo
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public List<(string Name, ulong Value)> Registers { get; } = [];
        public List<Frame> Frames { get; } = [];
        public List<string> Notes { get; } = [];
    }

    private sealed class Frame
    {
        public ulong RelPc { get; set; }
        public string Function { get; set; } = string.Empty;
        public ulong FunctionOffset { get; set; }
        public string File { get; set; } = string.Empty;
    }

    private sealed class Mapping
    {
        public ulong Begin { get; set; }
        public ulong End { get; set; }
        public string Access { get; set; } = "---";
        public string Name { get; set; } = string.Empty;
    }

    private sealed class LogLine
    {
        public string Timestamp { get; set; } = string.Empty;
        public uint Tid { get; set; }
        public uint Priority { get; set; }
        public string Tag { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }

    /// <summary>Just enough of the protobuf wire format to walk a message.</summary>
    private ref struct ProtoReader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _pos;

        public bool Next(out int field, out int wire)
        {
            if (_pos >= _data.Length)
            {
                field = wire = 0;
                return false;
            }

            var key = Varint();
            field = (int)(key >> 3);
            wire = (int)(key & 7);
            if (field == 0)
            {
                throw new FormatException("Field number 0.");
            }

            return true;
        }

        public ulong Varint()
        {
            ulong value = 0;
            for (var shift = 0; shift < 64; shift += 7)
            {
                if (_pos >= _data.Length)
                {
                    throw new FormatException("Truncated varint.");
                }

                var b = _data[_pos++];
                value |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                {
                    return value;
                }
            }

            throw new FormatException("Varint too long.");
        }

        public ReadOnlySpan<byte> Bytes()
        {
            var length = Varint();
            if (length > (ulong)(_data.Length - _pos))
            {
                throw new FormatException("Length past the end.");
            }

            var slice = _data.Slice(_pos, (int)length);
            _pos += (int)length;
            return slice;
        }

        public string String() => Encoding.UTF8.GetString(Bytes());

        public void Skip(int wire)
        {
            switch (wire)
            {
                case 0: Varint(); break;
                case 1: Advance(8); break;
                case 2: Bytes(); break;
                case 5: Advance(4); break;
                default: throw new FormatException("Unsupported wire type " + wire.ToString(CultureInfo.InvariantCulture));
            }
        }

        private void Advance(int count)
        {
            if (count > _data.Length - _pos)
            {
                throw new FormatException("Truncated field.");
            }

            _pos += count;
        }
    }
}
