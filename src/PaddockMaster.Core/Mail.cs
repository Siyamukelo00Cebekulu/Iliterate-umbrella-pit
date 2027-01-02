namespace PaddockMaster.Core;

public enum MailKind
{
    /// <summary>Targets, reviews and funding.</summary>
    Board,

    /// <summary>What the sponsor pays, and for what.</summary>
    Sponsor,

    /// <summary>How a race went.</summary>
    Race,

    /// <summary>Upgrades and worn parts.</summary>
    Car,

    /// <summary>Your staff: offers and goodbyes.</summary>
    Staff,

    /// <summary>Your drivers and their contracts.</summary>
    Driver,

    /// <summary>A member of staff whose contract is running out.</summary>
    Contract,

    /// <summary>How your drivers' pace moves.</summary>
    Growth,

    /// <summary>Next season's drivers: who is free, interviews and signings.</summary>
    Market,

    /// <summary>What to look at before the next race.</summary>
    Weekend
}

/// <summary>
/// One email in the player's inbox. <see cref="Round"/> is 0 before the
/// season's first weekend. <see cref="PersonId"/> names the member of staff or
/// the driver a question is about; <see cref="Outcome"/> says how the
/// question ended, and is null while it is open or when nothing was asked.
/// </summary>
public sealed record Mail(
    int Id,
    int Season,
    int Round,
    MailKind Kind,
    string From,
    string FromRole,
    string Subject,
    string Body,
    bool Read = false,
    Guid? PersonId = null,
    string? Outcome = null);

/// <summary>An email as the inbox shows it. <see cref="NeedsReply"/>: its question is still open.</summary>
public sealed record MailSnapshot(
    int Id,
    int Season,
    int Round,
    MailKind Kind,
    string From,
    string FromRole,
    string Subject,
    string Body,
    bool Read,
    bool NeedsReply,
    Guid? PersonId,
    string? Outcome);

/// <summary>
/// Keeps the inbox and words its emails. Nothing here draws from the
/// career's random numbers, so the emails never change what happens in it.
/// </summary>
public static class MailRules
{
    /// <summary>How many emails a save keeps: about three seasons' worth. The oldest drop off.</summary>
    public const int Capacity = 80;

    /// <summary>A driver whose deal ends with the season writes when this many races are left.</summary>
    public const int ContractReminderRaces = 4;

    /// <summary>The longest text an email may have, so the smallest window shows it whole.</summary>
    public const int MaxBodyLength = 330;

    /// <summary>Adds an email with the next free number.</summary>
    public static IReadOnlyList<Mail> Add(IReadOnlyList<Mail>? inbox, Mail mail)
    {
        IReadOnlyList<Mail> kept = inbox ?? Array.Empty<Mail>();
        int id = kept.Count == 0 ? 1 : kept.Max(item => item.Id) + 1;
        return kept.Append(mail with { Id = id }).TakeLast(Capacity).ToArray();
    }

    /// <summary>The name of the board's chair: one person for the whole career.</summary>
    internal static string ChairName(Team team) => StaffRules.PersonName($"chair:{team.Id}");

    /// <summary>The name of the person who writes for a sponsor.</summary>
    internal static string SponsorContact(SponsorAgreement sponsor) => StaffRules.PersonName($"sponsor:{sponsor.Id}");

    /// <summary>Who writes for a role: its holder, or the team office while the seat is empty.</summary>
    internal static (string Name, string Role) Sender(Team team, string role) =>
        team.Staff.FirstOrDefault(member => member.Role == role) is Staff holder
            ? (holder.Name, role)
            : ("Team office", "Administration");

    /// <summary>"P4", or "DNF" for a car that retired.</summary>
    internal static string Finish(RaceResult result) =>
        result.Status == "Retired" ? "DNF" : $"P{result.Position}";

    internal static string Points(int points) => points == 1 ? "1 point" : $"{points} points";

    /// <summary>A part's name inside a sentence: "front wing", but still "ERS".</summary>
    internal static string PartName(CarPart part) =>
        CarDevelopment.PartName(part) is var name && name == name.ToUpperInvariant() ? name : name.ToLowerInvariant();

    /// <summary>"a", "a and b", "a, b and c".</summary>
    internal static string List(IReadOnlyList<string> items) => items.Count switch
    {
        0 => string.Empty,
        1 => items[0],
        _ => string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1]
    };
}
