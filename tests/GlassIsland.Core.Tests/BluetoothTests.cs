using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class BluetoothTests
{
    static readonly DateTime Now = new(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void OnlyNewConnectionsAreReported()
    {
        var tracker = new BluetoothTracker();
        Assert.False(tracker.Update("kulaklık", true, Now)); // ilk liste: zaten bağlıydı
        Assert.False(tracker.Update("fare", false, Now));
        Assert.False(tracker.Update("kulaklık", false, Now)); // listeleme sırasında düzelen eski bilgi
        Assert.False(tracker.Update("kulaklık", true, Now));
        tracker.ListCompleted();
        Assert.True(tracker.Update("fare", true, Now));
        Assert.False(tracker.Update("fare", true, Now));
        Assert.True(tracker.Update("yeni eşleşen", true, Now));
    }

    [Fact]
    public void BriefDropDoesNotRepeatTheCard()
    {
        var tracker = new BluetoothTracker();
        tracker.Update("fare", false, Now);
        tracker.ListCompleted();
        Assert.True(tracker.Update("fare", true, Now));
        tracker.Update("fare", false, Now.AddMinutes(5));
        Assert.False(tracker.Update("fare", true, Now.AddMinutes(5.5)));
        tracker.Update("fare", false, Now.AddMinutes(10));
        Assert.True(tracker.Update("fare", true, Now.AddMinutes(12)));
    }

    [Theory]
    [InlineData(@"BTHLE\Dev_c60f8571ee7a\8&2331601b&0&c60f8571ee7a", "c6:0f:85:71:ee:7a", true)]
    [InlineData(@"BTHENUM\{0000111e-0000-1000-8000-00805f9b34fb}_LOCALMFG&005d\8&39e6a983&0&4072189D0B51_C00000000", "40:72:18:9d:0b:51", true)]
    [InlineData(@"BTHLE\Dev_c60f8571ee7a\8&2331601b&0&c60f8571ee7a", "40:72:18:9d:0b:51", false)]
    [InlineData(@"BTHLE\Dev_c60f8571ee7a\8&2331601b&0&c60f8571ee7a", "", false)]
    public void MatchesBatteryToDeviceByAddress(string instanceId, string address, bool expected) =>
        Assert.Equal(expected, BluetoothTracker.IsSameDevice(instanceId, address));

    [Fact]
    public void CardShowsBrieflyAndRespectsDoNotDisturb()
    {
        var machine = new IslandStateMachine();
        var device = new ConnectedDevice("JBL Tune 720BT", "Communication.Headset.Bluetooth", 80);
        machine.ShowDevice(device, Now);
        var view = machine.Current(Now);
        Assert.Equal((IslandViewKind.Device, device), (view.Kind, view.Device));
        Assert.Equal(IslandViewKind.Idle, machine.Current(Now + IslandStateMachine.DeviceDuration).Kind);
        machine.DoNotDisturb = true;
        machine.ShowDevice(device, Now);
        Assert.Equal(IslandViewKind.Idle, machine.Current(Now).Kind);
    }
}
