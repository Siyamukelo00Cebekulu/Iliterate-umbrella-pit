using System.Globalization;
using System.Runtime.CompilerServices;
using PaddockMaster.Cli;

namespace PaddockMaster.Tests;

/// <summary>
/// Every test writes money the same way, whatever country the machine is set
/// to: GitHub's machines are set to others than a developer's. A test about
/// another country's numbers sets its own.
/// </summary>
internal static class SameMoneyOnEveryMachine
{
    [ModuleInitializer]
    internal static void Set() => MoneyFormat.Use(CultureInfo.InvariantCulture);
}

public sealed class MoneyFormatTests
{
    [Fact]
    public void AComputerWithNoCountrySetStillShowsACurrency()
    {
        CultureInfo culture = MoneyFormat.WithCurrency(CultureInfo.InvariantCulture);

        Assert.Equal("R1,500", 1500.ToString("C0", culture));
        // The shared culture itself is left alone.
        Assert.Equal("¤", CultureInfo.InvariantCulture.NumberFormat.CurrencySymbol);
    }

    [Fact]
    public void AComputerWithACountryKeepsItsOwnMoney()
    {
        var pounds = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        pounds.NumberFormat.CurrencySymbol = "£";

        Assert.Same(pounds, MoneyFormat.WithCurrency(pounds));
    }

    [Fact]
    public async Task EveryTestWritesMoneyTheSameWay()
    {
        Assert.Equal("R1,500", $"{1500:C0}");
        Assert.Equal("R1,500", await Task.Run(() => $"{1500:C0}"));
    }
}
