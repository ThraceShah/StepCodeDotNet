using StepCodeDotNet.Base;
using Xunit;

public class Part21BoundaryTests
{
    // Handwritten syntax probe, independent of the downloaded CAD models.
    [Fact, Trait("Category", "Boundary")]
    public void LiteralsAndMultilineCommentPreserveAdjacentFields()
    {
        const string input = """
            ISO-10303-21;
            HEADER;
            FILE_DESCRIPTION(('syntax probe'),'2;1');
            FILE_NAME('probe','2026-01-01T00:00:00',(''),(''),'','','');
            FILE_SCHEMA(('PROBE'));
            ENDSEC;
            DATA;
            #1=PROBE('\S\D',
            /*
            */ "01234",#2);
            #2=PROBE('tail\X4\0001F680\X0\');
            ENDSEC;
            END-ISO-10303-21;
            """;
        var doc = StepParser.Parse(System.Text.Encoding.UTF8.GetBytes(input));
        var output = new System.Buffers.ArrayBufferWriter<byte>();
        StepWriter.Write(output, doc);
        var copy = StepParser.Parse(output.WrittenSpan);
        foreach (var lines in new[] { doc.Instances, copy.Instances })
        {
            Assert.Equal(2, lines.Count);
            var first = Assert.IsType<EntityExpress>(lines[0].Body);
            Assert.Equal(3, first.Args.Length);
            Assert.Equal(new StringExpress("\u00C4"), first.Args[0]);
            Assert.Equal(new BinaryExpress("01234"), first.Args[1]);
            Assert.Equal(new RefExpress(2), first.Args[2]);
            Assert.Equal(2, lines[1].LineNumber);
            var last = Assert.IsType<EntityExpress>(lines[1].Body);
            Assert.Equal(new StringExpress("tail\U0001F680"), Assert.Single(last.Args));
        }
    }
}
