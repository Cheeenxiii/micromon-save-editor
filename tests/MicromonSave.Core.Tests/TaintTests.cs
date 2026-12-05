using MicromonSave.Core.Save;

namespace MicromonSave.Core.Tests;

public class TaintTests
{
    [Theory]
    [InlineData("500", 1)]
    [InlineData("123456", 5)]
    [InlineData("50.000000", 3)]
    public void EncodeThenDecodeGivesTheInput(string s, int times)
    {
        var rng = new Random(1);
        Assert.Equal(s, Taint.Decode(Taint.Encode(s, times, rng), times));
    }

    [Fact]
    public void DecodesTheGameFormat()
    {
        // "NTAw" is base64 for "500", wrapped in two numbers from 10 to 99.
        Assert.Equal("500", Taint.Decode("98NTAw66", 1));
    }

    [Fact]
    public void EncodedRoundsAreWrappedInTwoDigitNumbers()
    {
        var s = Taint.Encode("7", 1, new Random(3));
        Assert.Matches("^[1-9][0-9]Nw==[1-9][0-9]$", s);
    }

    [Fact]
    public void PiecesSumBackToTheValue()
    {
        var rng = new Random(7);
        var values = Enumerable.Range(0, 2000).Select(i => i).Concat(Enumerable.Range(0, 2000).Select(_ => rng.Next(0, Taint.MaxMoney + 1)));
        foreach (var v in values)
        {
            var pieces = Taint.SplitPieces(v);
            Assert.Equal(Taint.PieceCount, pieces.Length);
            Assert.Equal(v, Taint.SumPieces(pieces));
        }
    }
}
