using System.Runtime.InteropServices;
using System.Text;

namespace StepCodeDotNet.Arena;

// Single owner, single thread. All views expire together on Reset or Dispose.
public sealed unsafe class StepArena(int pageSize = 256 * 1024) : IDisposable
{
    private readonly List<nint> pages = [];
    private byte* cursor;
    private long remaining;
    private bool disposed;
    public long AllocatedBytes { get; private set; }
    public long UsedBytes { get; private set; }

    public T* Alloc<T>(int count = 1) where T : unmanaged
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0) return null;
        long size = ((long)sizeof(T) * count + 7) & ~7L;
        if (size > remaining)
        {
            long capacity = (Math.Max(pageSize, size) + 63) & ~63L;
            pages.EnsureCapacity(pages.Count + 1);
            var page = (byte*)NativeMemory.AlignedAlloc(checked((nuint)capacity), 64);
            pages.Add((nint)page);
            AllocatedBytes += capacity;
            // Dedicated large blocks leave the active small page intact.
            if (size > pageSize)
            {
                NativeMemory.Clear(page, (nuint)size);
                UsedBytes += size;
                return (T*)page;
            }
            cursor = page;
            remaining = capacity;
        }
        T* result = (T*)cursor;
        NativeMemory.Clear(cursor, (nuint)size);
        cursor += size;
        remaining -= size;
        UsedBytes += size;
        return result;
    }

    public ArenaSpan<T> Array<T>(int n) where T : unmanaged => new(Alloc<T>(n), n);
    public ArenaString Copy(ReadOnlySpan<byte> bytes)
    {
        var p = Alloc<byte>(bytes.Length);
        bytes.CopyTo(new Span<byte>(p, bytes.Length));
        return new(p, bytes.Length);
    }
    public ArenaString Text(ReadOnlySpan<char> text)
    {
        var buf = Array<byte>(Encoding.UTF8.GetByteCount(text));
        Encoding.UTF8.GetBytes(text, buf.Span);
        return new(buf.Ptr, buf.Length);
    }

    public T Make<T>(int lineId = 0) where T : unmanaged, IConstructible<T> => T.Make(this, lineId);
    public void Reset()
    {
        foreach (var p in pages) NativeMemory.AlignedFree((void*)p);
        pages.Clear();
        cursor = null;
        remaining = AllocatedBytes = UsedBytes = 0;
    }
    public void Dispose()
    {
        Reset();
        disposed = true;
    }
}

public readonly unsafe struct ArenaSpan<T>(T* ptr, int length) where T : unmanaged
{
    public readonly T* Ptr = ptr;
    public readonly int Length = length;
    public Span<T> Span => new(Ptr, Length);
    public ref T this[int i] => ref Span[i];
}

public readonly unsafe struct ArenaString(byte* ptr, int length)
{
    public readonly byte* Ptr = ptr;
    public readonly int Length = length;
    public ReadOnlySpan<byte> Bytes => new(Ptr, Length);
    public override string ToString() => Encoding.UTF8.GetString(Bytes);
}

public interface IVisitor<T> where T : unmanaged, IVisitor<T>
{
    StepEntityRef Entity { get; }
    static abstract bool Matches(StepEntityRef entity);
    static abstract T Bind(StepEntityRef entity);
}

public interface IConstructible<T> : IVisitor<T> where T : unmanaged, IConstructible<T>
{
    static abstract T Make(StepArena arena, int id);
}

public unsafe struct StepRawHeader
{
    public int LineId;
    public ushort Kind;
    public ushort SchemaId;
    public static StepRawHeader Create(int id, ushort kind, ushort schema) =>
        new() { LineId = id, Kind = kind, SchemaId = schema };
    private static int sequence;
    public static ushort RegisterSchema() => checked((ushort)Interlocked.Increment(ref sequence));
}

public struct ComplexRoot
{
    public StepRawHeader Header;
    public ArenaSpan<StepEntityRef> Parts;
}

public readonly unsafe struct StepEntityRef(void* raw)
{
    public readonly void* Raw = raw;
    public ushort Kind => Raw == null ? (ushort)0 : ((StepRawHeader*)Raw)->Kind;
    public ushort SchemaId => Raw == null ? (ushort)0 : ((StepRawHeader*)Raw)->SchemaId;
    public int LineId => Raw == null ? 0 : ((StepRawHeader*)Raw)->LineId;
    public bool IsOpaque => Kind == ushort.MaxValue;
    public bool IsComplex => Raw != null && Kind == 0;
    internal ArenaSpan<StepEntityRef> Parts => IsComplex ? ((ComplexRoot*)Raw)->Parts : default;
    public int ComplexPartCount => Parts.Length;
    public void* FindLocal(ushort kind)
    {
        foreach (var part in Parts.Span)
            if (part.Kind == kind) return part.Raw;
        return null;
    }
    public bool Is<T>() where T : unmanaged, IVisitor<T> => T.Matches(this);
    public T As<T>() where T : unmanaged, IVisitor<T> =>
        Is<T>() ? T.Bind(this) : throw new InvalidCastException();
    public bool TryAs<T>(out T value) where T : unmanaged, IVisitor<T>
    {
        if (Is<T>()) { value = T.Bind(this); return true; }
        value = default;
        return false;
    }
}

// Value is always the first member. A setter also clears its Part 21 marker.
[StructLayout(LayoutKind.Sequential)]
public struct Slot<T> where T : unmanaged
{
    public T Value;
    public byte Marker;
}

public static unsafe class VisitorExtensions
{
    public static bool Is<TFrom, TTo>(this TFrom visitor)
        where TFrom : unmanaged, IVisitor<TFrom>
        where TTo : unmanaged, IVisitor<TTo> =>
        visitor.Entity.Is<TTo>();

    public static TTo As<TFrom, TTo>(this TFrom visitor)
        where TFrom : unmanaged, IVisitor<TFrom>
        where TTo : unmanaged, IVisitor<TTo> =>
        visitor.Entity.As<TTo>();

    public static bool TryAs<TFrom, TTo>(this TFrom visitor, out TTo value)
        where TFrom : unmanaged, IVisitor<TFrom>
        where TTo : unmanaged, IVisitor<TTo> =>
        visitor.Entity.TryAs(out value);

    public static VisitorSpanEnumerable<TVisitor> OfVisitor<TVisitor>(this ArenaSpan<StepEntityRef> span)
        where TVisitor : unmanaged, IVisitor<TVisitor> => new(span.Span);

    public static VisitorSpanEnumerable<TVisitor> OfVisitor<TVisitor>(this ReadOnlySpan<StepEntityRef> span)
        where TVisitor : unmanaged, IVisitor<TVisitor> => new(span);

    public static IEnumerable<TVisitor> OfVisitor<TVisitor>(this IEnumerable<StepEntityRef> entities)
        where TVisitor : unmanaged, IVisitor<TVisitor>
    {
        foreach (var entity in entities)
            if (entity.TryAs<TVisitor>(out var visitor))
                yield return visitor;
    }

    public static IEnumerable<TTo> OfVisitor<TFrom, TTo>(this IEnumerable<TFrom> visitors)
        where TFrom : unmanaged, IVisitor<TFrom>
        where TTo : unmanaged, IVisitor<TTo>
    {
        foreach (var visitor in visitors)
            if (visitor.Entity.TryAs<TTo>(out var target))
                yield return target;
    }
}

public readonly unsafe ref struct VisitorSpanEnumerable<TVisitor>(ReadOnlySpan<StepEntityRef> span)
    where TVisitor : unmanaged, IVisitor<TVisitor>
{
    private readonly ReadOnlySpan<StepEntityRef> span = span;
    public Enumerator GetEnumerator() => new(span);
    public VisitorSpanEnumerable<TOther> OfVisitor<TOther>() where TOther : unmanaged, IVisitor<TOther> => new(span);
    public int Count()
    {
        int n = 0;
        foreach (var _ in this) n++;
        return n;
    }
    public TVisitor[] ToArray()
    {
        var list = new List<TVisitor>();
        foreach (var item in this) list.Add(item);
        return [.. list];
    }

    public ref struct Enumerator(ReadOnlySpan<StepEntityRef> span)
    {
        private readonly ReadOnlySpan<StepEntityRef> span = span;
        private int index = -1;
        public TVisitor Current { get; private set; }

        public bool MoveNext()
        {
            while (++index < span.Length)
            {
                if (span[index].TryAs<TVisitor>(out var visitor))
                {
                    Current = visitor;
                    return true;
                }
            }
            return false;
        }
    }
}
