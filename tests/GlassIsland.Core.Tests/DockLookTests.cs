namespace GlassIsland.Core.Tests;

public class DockLookTests
{
    [Theory]
    [InlineData(false, true, DockStyle.Notch)]
    [InlineData(false, false, DockStyle.Islands)]
    [InlineData(true, true, DockStyle.Floating)]
    [InlineData(true, false, DockStyle.Floating)]
    public void Style_follows_open_apps_unless_the_old_look_is_chosen(bool floating, bool anyRunning, DockStyle expected) =>
        Assert.Equal(expected, DockLook.StyleFor(floating, anyRunning));

    [Theory]
    [InlineData("a B c D", "B D a c", 2)]
    [InlineData("a b", "a b", -1)]
    [InlineData("A B", "A B", -1)]
    [InlineData("", "", -1)]
    public void Running_items_come_first_and_keep_their_order(string input, string expected, int divider)
    {
        var (items, index) = DockLook.RunningFirst(input.Split(' '), s => s.Length > 0 && char.IsUpper(s[0]));
        Assert.Equal(expected.Split(' '), items);
        Assert.Equal(divider, index);
    }

    [Theory]
    [InlineData("a b c d", "b d", 0, 1)] // b'nin önüne
    [InlineData("a b c d", "b d", 1, 3)] // d'nin önüne
    [InlineData("a b c d", "b d", 2, 4)] // d'nin arkasına
    [InlineData("a b c", "a b", 2, 2)]
    public void Drop_inside_a_group_maps_to_the_shared_pin_order(string pins, string group, int slot, int expected) =>
        Assert.Equal(expected, DockLook.PinIndex(pins.Split(' '), group.Split(' '), slot));

    [Fact]
    public void First_pin_of_a_group_goes_to_the_end() => Assert.Equal(2, DockLook.PinIndex(["a", "b"], [], 0));
}
