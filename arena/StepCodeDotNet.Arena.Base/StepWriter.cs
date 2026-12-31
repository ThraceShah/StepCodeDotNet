using System.Buffers;
using System.Buffers.Text;
using System.Runtime.CompilerServices;
using System.Text;

namespace StepCodeDotNet.Arena;

public ref partial struct StepWriter
{
    private readonly IBufferWriter<byte> output;
    private Span<byte> buffer;
    private int used;

    public StepWriter(IBufferWriter<byte> output) =>
        this.output = output ?? throw new ArgumentNullException(nameof(output));

    public void Flush()
    {
        if (used > 0) output.Advance(used);
        used = 0;
        buffer = default;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Span<byte> Reserve(int size)
    {
        if (buffer.Length - used < size)
        {
            Flush();
            buffer = output.GetSpan(Math.Max(4096, size));
        }
        return buffer[used..];
    }

    public void Raw(scoped ReadOnlySpan<byte> token)
    {
        token.CopyTo(Reserve(token.Length));
        used += token.Length;
    }

    private void Byte(byte value)
    {
        Reserve(1)[0] = value;
        used++;
    }

    public void Integer(long value)
    {
        Utf8Formatter.TryFormat(value, Reserve(20), out int length);
        used += length;
    }

    public void Real(double value)
    {
        // Keep the sign of -0.0 and retain REAL syntax for integral values.
        int whole = unchecked((int)value);
        if (value == whole && (whole != 0 || !double.IsNegative(value)))
        {
            Integer(whole);
            Byte((byte)'.');
            return;
        }
        if (!double.IsFinite(value)) throw new InvalidOperationException("Non-finite real");
        var target = Reserve(32);
        Utf8Formatter.TryFormat(value, target, out int length);
        if (!target[..length].Contains((byte)'.'))
        {
            int e = target[..length].IndexOf((byte)'E');
            if (e < 0) e = length;
            target[e..length].CopyTo(target[(e+1)..]);
            target[e] = (byte)'.';
            length++;
        }
        used += length;
    }

    public void Boolean(bool value) => Raw(value ? ".T."u8 : ".F."u8);

    public void Logical(LOGICAL value)
    {
        if (value == LOGICAL.UNKNOWN) Raw(".U."u8);
        else if (value is LOGICAL.TRUE or LOGICAL.FALSE) Boolean(value == LOGICAL.TRUE);
        else throw new InvalidOperationException("Invalid logical");
    }

    internal EntityIndex Index;
    internal Dictionary<nint, int> Ids;
    internal Action<string, StepEntityRef> Edge;
    public string Field;
    public bool Compatible;
    internal unsafe int Id(StepEntityRef e) => Ids == null ? e.LineId :
        Ids.TryGetValue((nint)e.Raw, out int id) ? id : throw new InvalidOperationException("External reference");
    public unsafe void Reference(StepEntityRef e)
    {
        if (e.Raw == null) throw new InvalidOperationException("Null reference");
        if (Edge != null) { Edge(Field, e); return; }
        if (Ids == null && (!Index.TryGetValue(e.LineId, out var found) || found.Raw != e.Raw))
            throw new InvalidOperationException("External reference");
        Byte((byte)'#');
        Integer(Id(e));
    }
    public void Marker(byte marker) => Byte(marker);
    public void Binary(ArenaString value)
    {
        if (!StepReader.ValidBinary(value.Bytes)) throw new InvalidOperationException("Invalid binary literal");
        Byte(34);
        Raw(value.Bytes);
        Byte(34);
    }
    public void Text(ArenaString value)
    {
        Byte(39);
        var bytes = value.Bytes;
        while (!bytes.IsEmpty)
        {
            byte b = bytes[0];
            if (b >= 128)
            {
                if (Rune.DecodeFromUtf8(bytes, out var rune, out int count) != OperationStatus.Done)
                    throw new InvalidOperationException("Invalid UTF-8");
                byte digits = rune.IsBmp ? (byte)4 : (byte)8;
                Raw(rune.IsBmp ? @"\X2\"u8 : @"\X4\"u8);
                Utf8Formatter.TryFormat(rune.Value, Reserve(digits), out _, new StandardFormat('X', digits));
                used += digits;
                Raw(@"\X0\"u8);
                bytes = bytes[count..];
                continue;
            }
            bytes = bytes[1..];
            if (b is 39 or 92) Byte(b);
            if (b < 32 || b == 127)
            {
                Raw(@"\X\"u8);
                Utf8Formatter.TryFormat(b, Reserve(2), out _, new StandardFormat('X', 2));
                used += 2;
            }
            else Byte(b);
        }
        Byte(39);
    }
}
