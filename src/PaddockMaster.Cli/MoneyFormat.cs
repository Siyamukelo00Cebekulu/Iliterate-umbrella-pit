using System.Globalization;

namespace PaddockMaster.Cli;

/// <summary>
/// Money is written the way the player's computer writes it. A computer with
/// no country set, as many Linux ones are, has no currency and .NET would
/// print the placeholder "¤": the game's own R stands in for it.
/// </summary>
public static class MoneyFormat
{
    private const string NoCurrency = "¤";

    /// <summary><paramref name="culture"/> itself, or a copy with a currency when it has none.</summary>
    public static CultureInfo WithCurrency(CultureInfo culture)
    {
        if (culture.NumberFormat.CurrencySymbol != NoCurrency)
        {
            return culture;
        }

        var named = (CultureInfo)culture.Clone();
        named.NumberFormat.CurrencySymbol = "R";
        return named;
    }

    /// <summary>Uses <paramref name="culture"/>, with a currency, on this thread and every new one.</summary>
    public static void Use(CultureInfo culture)
    {
        CultureInfo named = WithCurrency(culture);
        CultureInfo.CurrentCulture = named;
        CultureInfo.DefaultThreadCurrentCulture = named;
    }
}
