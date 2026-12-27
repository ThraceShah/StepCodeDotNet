using System.Buffers;
using System.Text;
using StepCodeDotNet.Base;
using Xunit;

namespace StepCodeDotNet.Complex.Tests;

public class WriterTests
{
    [Fact]
    public void WritesAllDestinationsAndReadsCurrentArguments()
    {
        var doc = StepParser.Parse("""DATA;#2=(A(*,$,.T.,.F.,.U.,"23B") B('old',T((#2,0.))));ENDSEC;"""u8);
        var part = ((ComplexExpress)doc[2].Body).Parts[1];
        const string sample = "a'b\\中😀\n";
        part.Args[0] = new StringExpress(sample);
        var h = new StepHeader { Name = sample, Schemas = ["A", "B"], Author = ["O'Brien"] };
        var target = new ArrayBufferWriter<byte>();
        StepWriter.Write(target, doc, h);
        string file = Encoding.ASCII.GetString(target.WrittenSpan);
        Assert.StartsWith("ISO-10303-21;\nHEADER;\nFILE_DESCRIPTION((''),'2;1');", file);
        Assert.Contains(@"FILE_NAME('a''b\\\X2\4E2D\X0\\X4\0001F600\X0\\X2\000A\X0\','" + h.Timestamp + "',('O''Brien')", file);
        Assert.Contains("FILE_SCHEMA(('A','B'));\nENDSEC;\nDATA;\n#2=(A(*,$,.T.,.F.,.U.,\"23B\")B(", file);
        Assert.EndsWith("T((#2,0.))));\nENDSEC;\nEND-ISO-10303-21;\n", file);
        var copy = StepParser.Parse(target.WrittenSpan);
        Assert.Equal(sample, copy.Header.Name);
        Assert.Equal(part.Args[0], ((ComplexExpress)copy[2].Body).Parts[1].Args[0]);
        using var stream = new MemoryStream();
        StepWriter.Write(stream, copy);
        Assert.True(target.WrittenSpan.SequenceEqual(stream.ToArray()));
        string path = Path.GetTempFileName();
        try
        {
            StepWriter.Write(path, copy);
            Assert.True(target.WrittenSpan.SequenceEqual(File.ReadAllBytes(path)));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RetainsRealBitsAcrossBufferBoundaries()
    {
        double[] numbers = [-0d, 1e100, double.MaxValue, double.Epsilon, Math.PI, -123, 1e-200, -999999999, 1000000000, int.MinValue, int.MaxValue];
        var args = Enumerable.Range(0, 20000).Select(i => (IExpress)new RealExpress(numbers[i % numbers.Length])).ToArray();
        using var stream = new MemoryStream();
        StepWriter.Write(stream, new StepDocument([new(1, new EntityExpress("VALUES", args))]));
        var copy = (EntityExpress)StepParser.Parse(stream.ToArray())[1].Body;
        Assert.Equal(args.Length, copy.Args.Length);
        for (int i = 0; i < args.Length; i++)
            Assert.Equal(BitConverter.DoubleToInt64Bits(numbers[i % numbers.Length]),
                BitConverter.DoubleToInt64Bits(((RealExpress)copy.Args[i]).Value));
    }

    [Fact]
    public void RejectsBadValuesAndDanglingIds()
    {
        foreach (var value in new IExpress[] { new RefExpress(2), new BinaryExpress("2AC"), new StringExpress("\ud800"),
            new RealExpress(double.NaN), new RealExpress(double.PositiveInfinity), new EnumExpress("A;"),
            new EntityExpress("T", []) })
        {
            var doc = new StepDocument([new(7, new EntityExpress("TEST", [value]))]);
            Assert.Contains("#7", Assert.Throws<FormatException>(() => StepWriter.Write(Stream.Null, doc)).Message);
        }
        Assert.Throws<FormatException>(() => StepWriter.Write(Stream.Null, StepParser.Parse("DATA;#0=A();ENDSEC;"u8)));
    }
}
