using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;

namespace BoldingText.Core.Tests;

public class LinePlaceTests
{
    private static readonly PixelRect Line = new(66, 319, 700, 21);
    private static readonly PixelRect EndOfLineBefore = new(880, 295, 1, 21);

    [Fact]
    public void Ignores_the_end_of_the_line_before()
    {
        Assert.Equal(Line, LinePlace.Find([EndOfLineBefore, Line]));
        Assert.Equal(Line, LinePlace.Find([EndOfLineBefore with { Width = 5 }, Line]));
    }

    [Fact]
    public void Joins_pieces_side_by_side() => Assert.Equal(
        new PixelRect(66, 318, 760, 22), LinePlace.Find([Line, new PixelRect(766, 318, 60, 20), default]));

    [Fact]
    public void Text_on_several_lines_has_no_clear_place()
    {
        Assert.True(LinePlace.Find([Line, Line.Offset(0, 24)]).IsEmpty);
        Assert.True(LinePlace.Find([]).IsEmpty);
        Assert.True(LinePlace.Find([default]).IsEmpty);
    }

    [Fact]
    public void A_remnant_has_no_room_for_a_line()
    {
        Assert.False(LinePlace.HasRoomFor(new string('x', 115), new PixelRect(880, 652, 1, 21)));
        Assert.True(LinePlace.HasRoomFor(new string('x', 115), Line));
        Assert.True(LinePlace.HasRoomFor(" ill ", new PixelRect(0, 0, 9, 21)));
    }
}
