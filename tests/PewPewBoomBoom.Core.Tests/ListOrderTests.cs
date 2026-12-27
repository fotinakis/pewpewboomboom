using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class ListOrderTests
{
    private static readonly string[] Start = ["a", "b", "c"];

    [Theory]
    [InlineData("c", "a", "cab")]
    [InlineData("a", "c", "bac")]
    [InlineData("a", null, "bca")]
    [InlineData("a", "missing", "bca")]
    public void Moves_an_item(string moved, string? before, string expected) =>
        Assert.Equal(expected, string.Concat(ListOrder.Move(Start, i => i, moved, before)));

    [Theory]
    [InlineData("b", "b")]
    [InlineData("missing", "a")]
    public void Nothing_to_move_gives_the_same_list(string moved, string before) => Assert.Same(Start, ListOrder.Move(Start, i => i, moved, before));
}
