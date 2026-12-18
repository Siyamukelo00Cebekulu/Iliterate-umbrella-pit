using PaddockMaster.Cli;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class CrashReportTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "paddock-master-tests",
        Guid.NewGuid().ToString("N"));

    private string SaveDirectory => Path.Combine(_root, "saves");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void UnsavedProgressGoesToItsOwnSlotAndTheLastSaveIsUntouched()
    {
        var store = new SaveSlotStore(SaveDirectory);
        GameSession session = CreateCareer("Northstar Racing");
        store.Save("Northstar Racing", session.State);
        string saved = File.ReadAllText(store.PathFor("Northstar Racing"));
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);

        CareerRecovery recovery = CrashReport.SaveRecovery(store, "Northstar Racing", session.State);

        Assert.Equal(
            new CareerRecovery(RecoveryKind.Recovered, "Northstar Racing", "Northstar Racing (recovered)"),
            recovery);
        Assert.Equal(saved, File.ReadAllText(store.PathFor("Northstar Racing")));
        GameSession recovered = store.Load("Northstar Racing (recovered)", CreatePools());
        Assert.Equal(GamePhase.Management, recovered.State.Phase);
    }

    [Fact]
    public void NothingUnsavedMeansNoNewSlot()
    {
        var store = new SaveSlotStore(SaveDirectory);
        GameSession session = CreateCareer("Northstar Racing");
        store.Save("Northstar Racing", session.State);

        CareerRecovery recovery = CrashReport.SaveRecovery(store, "Northstar Racing", session.State);

        Assert.Equal(new CareerRecovery(RecoveryKind.UpToDate, "Northstar Racing"), recovery);
        Assert.Single(store.List());
    }

    [Fact]
    public void RecoveryThatCannotBeWrittenSaysSoWithoutThrowing()
    {
        // A file where the saves folder should be makes every save fail.
        Directory.CreateDirectory(_root);
        File.WriteAllText(SaveDirectory, "not a folder");
        var store = new SaveSlotStore(SaveDirectory);

        CareerRecovery recovery = CrashReport.SaveRecovery(
            store, "Northstar Racing", CreateCareer("Northstar Racing").State);

        Assert.Equal(new CareerRecovery(RecoveryKind.Failed, "Northstar Racing"), recovery);
    }

    [Theory]
    [InlineData("Northstar Racing", "Northstar Racing (recovered)")]
    [InlineData("Northstar Racing (recovered)", "Northstar Racing (recovered 2)")]
    [InlineData("Northstar Racing (recovered 2)", "Northstar Racing (recovered)")]
    public void RecoveryNeverLandsOnTheSlotInPlay(string slotName, string expected)
    {
        Assert.Equal(expected, CrashReport.RecoveryName(new SaveSlotStore(SaveDirectory), slotName));
    }

    [Fact]
    public void LongSlotNamesKeepTheRecoveredSuffix()
    {
        string slotName = new('A', 70);

        string recovered = CrashReport.RecoveryName(new SaveSlotStore(SaveDirectory), slotName);

        Assert.EndsWith(" (recovered)", SaveSlotStore.ToFileName(recovered));
    }

    [Fact]
    public void LogsSitBesideTheSavesFolder()
    {
        Assert.Equal(Path.Combine(_root, "logs"), CrashReport.LogDirectoryFor(SaveDirectory));
    }

    [Fact]
    public void LogHoldsTheVersionCareerAndFullError()
    {
        Exception exception = Thrown();
        var recovery = new CareerRecovery(RecoveryKind.Recovered, "Northstar Racing", "Northstar Racing (recovered)");

        string? path = CrashReport.WriteLog(
            Path.Combine(_root, "logs"), exception, "0.5.0", new DateTime(2026, 12, 18, 15, 30, 12), recovery);

        Assert.Equal(Path.Combine(_root, "logs", "crash-20261218-153012.txt"), path);
        string log = File.ReadAllText(path!);
        Assert.Contains("Paddock Master 0.5.0 crash report", log);
        Assert.Contains("Northstar Racing", log);
        Assert.Contains("Recovered -> Northstar Racing (recovered)", log);
        Assert.Contains("InvalidOperationException: The pit lane is on fire.", log);
        Assert.Contains(nameof(Thrown), log);
    }

    [Fact]
    public void LogThatCannotBeWrittenGivesNoPath()
    {
        Directory.CreateDirectory(_root);
        string notAFolder = Path.Combine(_root, "logs");
        File.WriteAllText(notAFolder, "not a folder");

        Assert.Null(CrashReport.WriteLog(
            notAFolder, Thrown(), "0.5.0", DateTime.Now, new CareerRecovery(RecoveryKind.NoCareer)));
    }

    [Fact]
    public void ScreenNamesBothSlotsAndTheLog()
    {
        string output = Render(
            new CareerRecovery(RecoveryKind.Recovered, "Northstar Racing", "Northstar Racing (recovered)"),
            "C:\\saves\\logs\\crash-20261218-153012.txt");

        Assert.Contains("HIT A PROBLEM AND HAS TO CLOSE", output);
        Assert.Contains("\"Northstar Racing (recovered)\"", output);
        Assert.Contains("Your last save, \"Northstar Racing\", is untouched.", output);
        Assert.Contains("crash-20261218-153012.txt", output);
        Assert.Contains("Press any key to close.", output);
    }

    [Fact]
    public void ScreenLeavesABlankLineBetweenItsParts()
    {
        string[] lines = Render(new CareerRecovery(RecoveryKind.NoCareer), "crash.txt")
            .Split('\n')
            .Select(line => line.Trim())
            .ToArray();

        int header = Array.FindIndex(lines, line => line.Contains("HAS TO CLOSE"));
        Assert.Equal(string.Empty, lines[header + 1]);
        Assert.Equal("Your saved careers are untouched.", lines[header + 2]);
        Assert.Equal(string.Empty, lines[header + 3]);
    }

    [Fact]
    public void ScreenSaysWhenProgressCouldNotBeKept()
    {
        string output = Render(new CareerRecovery(RecoveryKind.Failed, "Northstar Racing"), logPath: null);

        Assert.Contains("Your unsaved progress could not be kept.", output);
        Assert.Contains("Your last save, \"Northstar Racing\", is untouched.", output);
        Assert.Contains("No error report could be written.", output);
        Assert.Contains("The pit lane is on fire.", output);
    }

    [Fact]
    public void ScreenWithoutACareerOnlyReassures()
    {
        string output = Render(new CareerRecovery(RecoveryKind.NoCareer), "crash.txt");

        Assert.Contains("Your saved careers are untouched.", output);
        Assert.DoesNotContain("recovered", output);
    }

    [Fact]
    public void ErrorTextWithMarkupCharactersRendersAsWritten()
    {
        var console = new TestConsole().Width(80).Height(24);

        console.Write(CrashReport.Build(
            new InvalidOperationException("Index [3] was out of range [/]"),
            new CareerRecovery(RecoveryKind.NoCareer),
            logPath: null));

        Assert.Contains("Index [3] was out of range [/]", console.Output);
    }

    private static string Render(CareerRecovery recovery, string? logPath)
    {
        var console = new TestConsole().Width(80).Height(24);
        console.Write(CrashReport.Build(Thrown(), recovery, logPath));
        return console.Output;
    }

    /// <summary>An exception with a real stack trace, as a crash would have.</summary>
    private static Exception Thrown()
    {
        try
        {
            throw new InvalidOperationException("The pit lane is on fire.");
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }
    }

    private static GameSession CreateCareer(string teamName)
    {
        GameSession session = GameSession.Create(42, CreatePools());
        Assert.True(session.Execute(new CreateTeamCommand(teamName)).Succeeded);
        return session;
    }

    private static NamePools CreatePools()
    {
        return ContentLoader.LoadNamePools(
            Path.Combine(AppContext.BaseDirectory, "content", "name-pools.json"));
    }
}
