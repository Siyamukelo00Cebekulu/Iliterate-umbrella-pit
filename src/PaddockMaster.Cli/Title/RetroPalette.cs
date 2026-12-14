using Spectre.Console;

namespace PaddockMaster.Cli.Title;

/// <summary>Amber-monochrome colours for the retro screens, like an old amber CRT.</summary>
public static class RetroPalette
{
    public static readonly Color Amber = new(255, 176, 0);
    public static readonly Color AmberDim = new(150, 100, 0);
    public static readonly Color AmberBright = new(255, 214, 128);

    public static string Normal(string text) => Styled("rgb(255,176,0)", text);

    public static string Dim(string text) => Styled("rgb(150,100,0)", text);

    public static string Bright(string text) => Styled("bold rgb(255,214,128)", text);

    /// <summary>A red start light.</summary>
    public static string StartLightRed(string text) => Styled("bold rgb(255,32,24)", text);

    /// <summary>A green start light.</summary>
    public static string StartLightGreen(string text) => Styled("bold rgb(60,230,90)", text);

    /// <summary>Black text on an amber bar, for the highlighted menu item.</summary>
    public static string Selected(string text) => Styled("black on rgb(255,176,0)", text);

    private static string Styled(string style, string text) => $"[{style}]{Markup.Escape(text)}[/]";
}
