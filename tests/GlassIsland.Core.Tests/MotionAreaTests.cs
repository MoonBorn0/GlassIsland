using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class MotionAreaTests
{
    static byte[] Frame(int columns, int rows, params (int X, int Y)[] on)
    {
        var frame = new byte[columns * rows];
        foreach (var (x, y) in on) frame[y * columns + x] = 80;
        return frame;
    }

    [Fact]
    public void FindsSingleMovingBlock()
    {
        var area = new MotionArea(8, 6);
        area.Add(Frame(8, 6));
        area.Add(Frame(8, 6, (2, 1), (3, 1), (2, 2)));
        Assert.True(area.Any);
        Assert.Equal((2, 1, 4, 3), area.Box((0, 0, 8, 6)));
    }

    [Fact]
    public void ChoosesLargerOfSeparateBlocks()
    {
        var area = new MotionArea(12, 8);
        area.Add(Frame(12, 8));
        area.Add(Frame(12, 8, (0, 0), (1, 0), (0, 1), (8, 3), (9, 3), (10, 3), (8, 4), (9, 4), (10, 4)));
        Assert.Equal((8, 3, 11, 5), area.Box((0, 0, 12, 8)));
    }

    [Fact]
    public void JoinsCellsSeparatedByOneCellAndRestrictsWithin()
    {
        var area = new MotionArea(8, 5);
        area.Add(Frame(8, 5));
        area.Add(Frame(8, 5, (1, 1), (3, 1), (6, 1)));
        Assert.Equal((1, 1, 4, 2), area.Box((0, 0, 5, 5)));
        Assert.Equal((6, 1, 7, 2), area.Box((5, 0, 8, 5)));
        Assert.Null(area.Box((0, 0, 1, 5)));
    }

    [Fact]
    public void NoChangeAndThresholdAreExact()
    {
        var area = new MotionArea(3, 1);
        area.Add(new byte[] { 0, 0, 0 });
        area.Add(new byte[] { 6, 7, 0 });
        Assert.True(area.Any);
        Assert.Equal((1, 0, 2, 1), area.Box((0, 0, 3, 1)));
        var still = new MotionArea(2, 1);
        still.Add(new byte[] { 20, 30 }); still.Add(new byte[] { 20, 30 });
        Assert.False(still.Any);
        Assert.Null(still.Box((0, 0, 2, 1)));
    }

    [Fact]
    public void RejectsWrongFrameSize() => Assert.Throws<ArgumentException>(() => new MotionArea(2, 2).Add(new byte[3]));
}
