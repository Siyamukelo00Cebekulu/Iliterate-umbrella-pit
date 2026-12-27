namespace PaddockMaster.Cli.Screens;

/// <summary>
/// Where a name comes from, for the portrait. In rising order: when a first
/// name and a surname differ, the later one decides the face.
/// </summary>
public enum NameOrigin
{
    /// <summary>Not a name we know, or one carried by all kinds of people (Walker, Grant).</summary>
    Anywhere,
    European,
    Latin,
    EastAsian,
    MiddleEastern,
    SouthAsian,
    African
}

/// <summary>
/// The origin of every first name and surname the game hands out, so a
/// portrait fits the name under it, and which first names never get a beard.
/// Add new names here too: a test checks that no generated name is missing.
/// </summary>
public static class NameOrigins
{
    private static readonly IReadOnlyDictionary<string, NameOrigin> Surnames = Table(
        (NameOrigin.African, "Achebe Mahlangu Mensah Ncube Okafor Okoro Osei"),
        (NameOrigin.SouthAsian, "Shah"),
        (NameOrigin.MiddleEastern, "Hassan"),
        (NameOrigin.EastAsian, "Ito Kim Nakamura Sato Tanaka"),
        (NameOrigin.Latin, "Castillo Costa Diaz Ferreira Reyes Silva Torres"),
        (NameOrigin.European,
            "Albers Becker Berg Bianchi Brandt Dubois Haas Holm Ivanova Jansen Jensen Kovac Kovacs Kowalski " +
            "Kruger Laurent Lindqvist Lund Marin Moreau Novak Petrov Rossi Varga Vogel"),
        (NameOrigin.Anywhere, "Foster Grant Hale Mercer Walker"));

    private static readonly IReadOnlyDictionary<string, NameOrigin> FirstNames = Table(
        (NameOrigin.African, "Amara Kwame Nia Sipho Thabo Zanele"),
        (NameOrigin.SouthAsian, "Arjun Priya Ravi"),
        (NameOrigin.MiddleEastern, "Aisha Fatima Idris Leila Omar"),
        (NameOrigin.EastAsian, "Hana Kenji Mei Yuki"),
        (NameOrigin.Latin, "Diego Mateo Rafael"),
        (NameOrigin.European,
            "Amelie Bruno Clara Elena Elias Felix Greta Hugo Ingrid Jonas Lars Lena Luca Marta Milo Niko Oscar " +
            "Pieter Ruben Sofia Tomas"));

    /// <summary>Women's names, and names shared by women and men (Quinn, Yuki): no beard and no bald head.</summary>
    private static readonly IReadOnlySet<string> Beardless = Names(
        "Aisha Amara Amelie Carla Clara Elena Fatima Greta Hana Ingrid Ivy Jade Leila Lena Lina Marta Maya Mei " +
        "Nadia Nia Priya Quinn Sara Sofia Yuki Zanele Zara");

    private static readonly IReadOnlySet<string> MayHaveBeard = Names(
        "Alex Andre Arjun Ben Bruno Daniel Diego Elias Felix Gabriel Hugo Idris Jonas Kai Kenji Kwame Lars Luca " +
        "Martin Mateo Milo Niko Omar Oscar Pieter Rafael Ravi Ruben Sipho Thabo Theo Tomas");

    /// <summary>Whether this person may have a beard, a moustache or a bald head. Names we do not know may.</summary>
    public static bool CanHaveBeard(string name) => !Beardless.Contains(name.Split(' ')[0]);

    public static bool KnowsFirstName(string firstName) => Beardless.Contains(firstName) || MayHaveBeard.Contains(firstName);

    /// <summary>
    /// The origin of a full name. An African surname always gives
    /// <see cref="NameOrigin.African"/>, whatever the first name.
    /// </summary>
    public static NameOrigin Of(string name)
    {
        string[] parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return NameOrigin.Anywhere;
        }

        NameOrigin surname = Surnames.GetValueOrDefault(parts[^1]);
        NameOrigin first = FirstNames.GetValueOrDefault(parts[0]);
        return surname > first ? surname : first;
    }

    public static bool KnowsSurname(string surname) => Surnames.ContainsKey(surname);

    private static HashSet<string> Names(string names) => new(names.Split(' '), StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, NameOrigin> Table(params (NameOrigin Origin, string Names)[] groups) => groups
        .SelectMany(group => group.Names.Split(' ').Select(name => (name, group.Origin)))
        .ToDictionary(pair => pair.name, pair => pair.Origin, StringComparer.OrdinalIgnoreCase);
}
