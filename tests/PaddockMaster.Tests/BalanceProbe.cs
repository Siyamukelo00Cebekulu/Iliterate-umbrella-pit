using System.Text;
using PaddockMaster.Core;
namespace PaddockMaster.Tests;
public sealed class BalanceProbe
{
    private static bool Engaged;
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Probe(bool engaged)
    {
        Engaged = engaged;
        var pools = ContentLoader.LoadNamePools(@"c:\Users\USER-PC\Documents\projects\paddock-master\content\name-pools.json");
        var sb = new StringBuilder();
        var winsByStrength = new Dictionary<int, int>();
        var statusCount = new Dictionary<string, int>();
        int races = 0; var playerPos = new List<int>(); var lapped = new List<int>(); var gapP1P10 = new List<double>();
        var champGaps = new List<int>(); var playerConstructor = new List<int>(); var playerBudgetEnd = new List<int>();
        var distinctWinners = new List<int>();
        for (int seed = 1; seed <= 12; seed++)
        {
            var s = GameSession.Create(seed * 7919, pools);
            s.Execute(new CreateTeamCommand("Probe Racing"));
            s.Execute(new AdvancePhaseCommand(GamePhase.Management));
            var r0 = s.Execute(new StartSeasonCommand(8, 8));
            if (seed == 1) sb.AppendLine($"start: {r0.Succeeded} {r0.Error} budget {s.State.PlayerTeam!.Budget}");
            var winners = new HashSet<string>();
            int n = s.State.Season!.Calendar.Count;
            for (int e = 0; e < n; e++)
            {
                if (Engaged)
                {
                    foreach (var part in CarDevelopment.PartsOf(s.State.PlayerTeam!).Where(p => p.Condition < 35))
                        s.Execute(new ReplacePartCommand(part.Part));
                    foreach (var part in CarDevelopment.AllParts)
                        foreach (var spec in CarDevelopment.Available(s.State.PlayerTeam!, part))
                            if (s.State.PlayerTeam!.Budget > 3_000_000) s.Execute(new StartPartProjectCommand(part, spec.Id));
                }
                int before = s.State.PlayerTeam!.Budget;
                s.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true));
                var res = s.Execute(new CompleteCurrentSeasonRaceCommand());
                if (!res.Succeeded) { sb.AppendLine($"seed {seed} e{e} fail {res.Error}"); break; }
                var results = res.Events.OfType<SeasonRaceCompletedEvent>().Single().Results;
                races++;
                winners.Add(results[0].TeamName);
                foreach (var r in results) statusCount[r.Status] = statusCount.GetValueOrDefault(r.Status) + 1;
                int maxLaps = results.Max(r => r.LapsCompleted);
                lapped.Add(results.Count(r => r.Status != "Retired" && r.LapsCompleted < maxLaps));
                var fin = results.Where(r => r.LapsCompleted == maxLaps).OrderBy(r => r.Position).ToList();
                if (fin.Count >= 10) gapP1P10.Add((fin[9].TotalTime - fin[0].TotalTime) / maxLaps);
                foreach (var r in results.Where(r => r.TeamName == "Probe Racing")) playerPos.Add(r.Position);
                if (seed <= 2) sb.AppendLine($"seed {seed} {s.State.Season.Calendar[e].Name,-14} laps {maxLaps} win {results[0].TeamName,-22} player {string.Join(",", results.Where(r => r.TeamName == "Probe Racing").Select(r => r.Position + (r.Status == "Retired" ? "R" : "")))} budget {before:N0}->{s.State.PlayerTeam!.Budget:N0} lapped {lapped[^1]} dnf {results.Count(r => r.Status == "Retired")}");
                if (e < n - 1) s.Execute(new AdvanceToNextSeasonEventCommand());
            }
            var snap = s.GetSnapshot();
            var cons = snap.Season!.ConstructorStandings;
            playerConstructor.Add(cons.ToList().FindIndex(c => c.Name == "Probe Racing") + 1);
            champGaps.Add(cons[0].Points - cons[^1].Points);
            playerBudgetEnd.Add(snap.Team!.Budget);
            distinctWinners.Add(winners.Count);
            sb.AppendLine($"seed {seed}: winners {winners.Count} champ {cons[0].Name} {cons[0].Points} last {cons[^1].Points} player P{playerConstructor[^1]} ({cons.First(c => c.Name == "Probe Racing").Points}) budget {snap.Team.Budget:N0} outcome {snap.Season.Outcome}");
            if (seed == 1)
            {
                foreach (var c in snap.Team.Finances!.Categories!) sb.AppendLine($"   {c.Category,-14} +{c.Income:N0} -{c.Expense:N0}");
                foreach (var ai in s.State.AiTeams!) sb.AppendLine($"   AI {ai.Name,-22} budget {ai.Budget:N0} car P{ai.Car.Power} A{ai.Car.Aero} R{ai.Car.Reliability}");
                sb.AppendLine($"   player car P{s.State.PlayerTeam!.Car.Power} A{s.State.PlayerTeam.Car.Aero} R{s.State.PlayerTeam.Car.Reliability}; drivers {string.Join(", ", s.State.PlayerTeam.Drivers.Select(d => d.Name + " " + d.Pace))}");
                foreach (var ai in s.State.AiTeams!) sb.AppendLine($"   AI {ai.Name,-22} drivers {string.Join(", ", ai.Drivers.Select(d => d.Pace))}");
            }
        }
        sb.AppendLine($"races {races}; statuses {string.Join(", ", statusCount.Select(k => k.Key + "=" + k.Value))}");
        sb.AppendLine($"player avg pos {playerPos.Average():F1}, best {playerPos.Min()}, points finishes {playerPos.Count(p => p <= 10) * 100.0 / playerPos.Count:F0}%");
        sb.AppendLine($"lapped per race {lapped.Average():F1}; P1-P10 gap per lap {gapP1P10.DefaultIfEmpty().Average():F2}s");
        sb.AppendLine($"constructor pos {string.Join(",", playerConstructor)}; distinct winners {string.Join(",", distinctWinners)}; end budgets {string.Join(", ", playerBudgetEnd.Select(b => b.ToString("N0")))}");
        File.WriteAllText(@"C:\Users\USER-PC\AppData\Local\Temp\claude\s\793775479558\scratchpad\balance" + (engaged ? "-engaged" : "") + ".txt", sb.ToString());
    }
}
