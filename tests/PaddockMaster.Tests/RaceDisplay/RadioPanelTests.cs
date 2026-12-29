using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class RadioPanelTests
{
    [Fact]
    public void RadioPanelShowsUnreadMessagesAndQuickReplyOptions()
    {
        var console = new TestConsole()
            .Width(220)
            .Height(70);
        var view = new RaceView(
            12,
            24,
            TimeSpan.FromMinutes(35),
            RaceSessionPhase.Racing,
            RaceFlagState.Green,
            true,
            Radio: new RadioPanelView(
                1,
                new[]
                {
                    new RadioMessageView(
                        12,
                        "23:08",
                        RadioMessageType.Driver,
                        "HALE",
                        "ENGINEER",
                        "How long do I have?",
                        IsUnread: true,
                        NeedsReply: true,
                        QuickOptions: new[] { "Box this lap", "Stay out", "Manage tyres" })
                }));

        console.Write(new PitWallScreenRenderer(new Theme(noColor: true)).Build(
            view,
            console.Profile.Width,
            console.Profile.Height));

        Assert.Contains("RADIO", console.Output);
        Assert.Contains("1 UNREAD", console.Output);
        Assert.Contains("DRV", console.Output);
        // The answers are in the decision bar; the one without a key is spelled out under the call too.
        Assert.Contains("! ENGINEER  How long do I have?", console.Output);
        Assert.Contains("[Y] Box this lap", console.Output);
        Assert.Contains("Or Stay out: ENTER, Reply", console.Output);
        Assert.Contains("[N] Manage tyres", console.Output);
    }
}
