using System.Text;
using System.Buffers;

namespace StepCodeDotNet.Base;

internal static class StepInput
{
    public static T Load<T>(string path, Func<ReadOnlySpan<byte>, T> read)
    {
        using var stream = File.OpenRead(path);
        int size = checked((int)stream.Length);
        byte[] bytes = ArrayPool<byte>.Shared.Rent(size);
        try
        {
            stream.ReadExactly(bytes.AsSpan(0, size));
            return read(bytes.AsSpan(0, size));
        }
        finally { ArrayPool<byte>.Shared.Return(bytes); }
    }
}

// Keep the physical slice for SourceText. Only split tokens need scratch storage.
internal ref struct Statements
{
    private ReadOnlySpan<byte> file;
    private bool inData, found, inHeader;
    internal StepHeader Header;
    private byte[] scratch;
    public ReadOnlySpan<byte> Original { get; private set; }
    public int Offset(int total) => total - file.Length - Original.Length;

    public Statements(ReadOnlySpan<byte> bytes) =>
        file = bytes.StartsWith(Encoding.UTF8.Preamble) ? bytes[3..] : bytes;

    public void Dispose()
    {
        if (scratch != null) ArrayPool<byte>.Shared.Return(scratch);
        scratch = null;
    }

    public ReadOnlySpan<byte> Normalize(ReadOnlySpan<byte> input)
    {
        int start = input.IndexOfAny((byte)13, (byte)10, (byte)9);
        if (start < 0) return input;
        if (scratch == null || scratch.Length < input.Length)
        {
            Dispose();
            scratch = ArrayPool<byte>.Shared.Rent(input.Length);
        }
        input[..start].CopyTo(scratch);
        int count = start;
        foreach (byte b in input[start..])
            if (b is not (13 or 10 or 9)) scratch[count++] = b;
        return scratch.AsSpan(0, count);
    }

    public bool Next(out StepReader reader)
    {
        while (true)
        {
            StepReader.Skip(ref file);
            if (file.IsEmpty || file.StartsWith("END-ISO-10303-21;"u8)) break;
            Original = Statement(ref file);
            reader = new(Normalize(Original));
            if (!inData)
            {
                if (reader.Section("DATA"u8)) found = inData = true;
                else if (Header != null)
                {
                    if (reader.Section("HEADER"u8)) inHeader = true;
                    else if (reader.Section("ENDSEC"u8)) inHeader = false;
                    else if (inHeader) Header = Header.Read(reader);
                }
            }
            else if (reader.Section("ENDSEC"u8)) inData = false;
            else return true;
        }
        if (inData || !found) throw new FormatException("Missing DATA or ENDSEC.");
        reader = default;
        return false;
    }

    private static ReadOnlySpan<byte> Statement(scoped ref ReadOnlySpan<byte> file)
    {
        int i = 0;
        while (i < file.Length)
        {
            int offset = file[i..].IndexOfAny((byte)';', (byte)'\'', (byte)'/');
            if (offset < 0) break;
            i += offset;
            if (file[i] == ';')
            {
                var result = file[..++i];
                file = file[i..];
                return result;
            }
            if (file[i] == '\'')
            {
                int end = file[(i+1)..].IndexOf((byte)'\'');
                if (end < 0) throw new FormatException("Unterminated STEP string.");
                i += end + 2;
            }
            else if (file[i..].StartsWith("/*"u8))
            {
                var tail = file[i..];
                StepReader.Skip(ref tail);
                i = file.Length - tail.Length;
            }
            else i++;
        }
        throw new FormatException("Missing statement terminator.");
    }
}
