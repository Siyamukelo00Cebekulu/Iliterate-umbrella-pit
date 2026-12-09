using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class DashboardThemeTests
{
    [Fact]
    public void AsciiThemeIsAppliedToDashboardPanels()
    {
        var console = new TestConsole()
            .Width(120)
            .Height(40);
        GameSession session = GameSession.Create(2026, CreateNamePools());
        session.Execute(new CreateTeamCommand("Northstar"));

        new DashboardRenderer(
            new Theme(noColor: true, ascii: true),
            console).Render(session.GetSnapshot(), DashboardSection.Overview);

        Assert.Contains("=== PADDOCK MASTER ===", console.Output);
        Assert.Contains("+", console.Output);
        Assert.DoesNotContain("╭", console.Output);
        Assert.DoesNotContain("─", console.Output);
    }

    private static NamePools CreateNamePools()
    {
        return new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
    }
}
