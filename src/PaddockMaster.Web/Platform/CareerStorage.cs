using System.Reflection;
using System.Runtime.CompilerServices;
using PaddockMaster.Cli.RaceDisplay.Pixels;

namespace PaddockMaster.Web.Platform;

/// <summary>
/// The game saves to files, and a page's files are gone when it closes. So
/// every file under <see cref="Root"/> is also kept in the browser's storage
/// and put back before the game starts.
/// </summary>
internal static class CareerStorage
{
    /// <summary>Holds the saves folder given in game-worker.js, and what the game puts beside it.</summary>
    private const string Root = "/paddock";

    private const int LookEveryMilliseconds = 250;
    private static readonly Dictionary<string, (DateTime Time, long Length)> Kept = new();
    private static long _nextLook;

    [ModuleInitializer]
    internal static void Start()
    {
        UnpackContent();
        Directory.CreateDirectory(Root);
        for (int index = 0; index < Browser.StoredCount(); index++)
        {
            string path = Browser.StoredPath(index);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, Browser.StoredText(index));
            File.SetLastWriteTimeUtc(path, DateTime.UnixEpoch.AddMilliseconds(Browser.StoredTime(index)));
            Kept[path] = Stamp(path);
        }

        PixelScreen.CellsChanged = Browser.CellsChanged;
    }

    /// <summary>Puts the content files where the game looks for them.</summary>
    private static void UnpackContent()
    {
        Assembly game = typeof(CareerStorage).Assembly;
        foreach (string name in game.GetManifestResourceNames().Where(name => name.StartsWith("content/", StringComparison.Ordinal)))
        {
            string path = Path.Combine(AppContext.BaseDirectory, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using Stream content = game.GetManifestResourceStream(name)!;
            using FileStream file = File.Create(path);
            content.CopyTo(file);
        }
    }

    /// <summary>Hands the page every file that is new, changed or deleted since the last look.</summary>
    public static void Keep()
    {
        long now = Environment.TickCount64;
        if (now < _nextLook)
        {
            return;
        }

        _nextLook = now + LookEveryMilliseconds;
        string[] files = Directory.GetFiles(Root, "*", SearchOption.AllDirectories);
        foreach (string path in files)
        {
            (DateTime Time, long Length) stamp = Stamp(path);
            if (!Kept.TryGetValue(path, out var kept) || kept != stamp)
            {
                Browser.Store(path, File.ReadAllText(path), (stamp.Time - DateTime.UnixEpoch).TotalMilliseconds);
                Kept[path] = stamp;
            }
        }

        foreach (string path in Kept.Keys.Except(files).ToArray())
        {
            Browser.Forget(path);
            Kept.Remove(path);
        }
    }

    private static (DateTime, long) Stamp(string path)
    {
        var file = new FileInfo(path);
        return (file.LastWriteTimeUtc, file.Length);
    }
}
