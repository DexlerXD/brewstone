using BrewStone.Client.Dev;
using BrewStone.Client.Menu;
using Godot;

namespace BrewStone.Client.Ui;

/// <summary>What picture of a card: the square art, or the wide strip used in deck lists.</summary>
public enum ArtKind
{
    Art,
    Tile,
}

/// <summary>
/// Card pictures. Looked up by card id, in this order:
/// <list type="number">
/// <item>res://assets/art/ — art for your own cards, kept in the repository (ID.png / .jpg / .webp; strips in tiles/);</item>
/// <item>cards-cache/art/custom/ — your local pictures, they override everything downloaded;</item>
/// <item>cards-cache/art/256x/ and tiles/ — downloaded from HearthstoneJSON (Blizzard's art: stays on your computer,
/// is never committed, like the card data).</item>
/// </list>
/// A missing picture is downloaded in the background (if that's on) and appears when it arrives.
/// </summary>
public static class CardArt
{
    private static readonly string[] Extensions = { "png", "jpg", "jpeg", "webp" };
    private static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private static readonly SemaphoreSlim Downloads = new(6);

    private static readonly Dictionary<(string, ArtKind), Texture2D?> Loaded = new();
    private static readonly Dictionary<(string, ArtKind), List<Action<Texture2D?>>> Waiting = new();

    private static bool? _enabled;
    private static bool? _download;

    /// <summary>Show pictures at all (setting "Арты карт").</summary>
    public static bool Enabled
    {
        get => _enabled ??= Settings.Load().GetValue("art", "enabled", true).AsBool() && !DevDriver.Has("no-art");
        set
        {
            _enabled = value;
            Settings.Update(c => c.SetValue("art", "enabled", value));
        }
    }

    /// <summary>Download missing pictures while playing (setting "Скачивать недостающие").</summary>
    public static bool DownloadMissing
    {
        get => _download ??= Settings.Load().GetValue("art", "download", true).AsBool();
        set
        {
            _download = value;
            Settings.Update(c => c.SetValue("art", "download", value));
        }
    }

    /// <summary>HearthstoneJSON's image server (--art-url for tests).</summary>
    public static string BaseUrl => (DevDriver.Get("art-url") ?? "https://art.hearthstonejson.com/v1").TrimEnd('/');

    public static string CacheDirectory => Path.Combine(CardDataStore.CacheDirectory, "art");

    public static string CustomDirectory => Path.Combine(CacheDirectory, "custom");

    /// <summary>
    /// Puts the card's picture into <paramref name="frame"/> (filling it, cropped to fit; the frame
    /// should clip its children) as soon as it's available. Returns the picture node, which stays
    /// empty while the picture is missing.
    /// </summary>
    /// <param name="onShown">Called once the picture is shown (to hide placeholder text).</param>
    public static TextureRect Show(Control frame, string cardId, ArtKind kind = ArtKind.Art, Action? onShown = null)
    {
        var picture = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = frame.Size,
        };
        picture.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        frame.AddChild(picture);

        if (Enabled)
        {
            Request(cardId, kind, texture =>
            {
                if (texture is null || !GodotObject.IsInstanceValid(picture))
                    return;
                picture.Texture = texture;
                onShown?.Invoke();
            });
        }

        return picture;
    }

    /// <summary>Gets a picture: right away if it's loaded or on disk, later if it has to be downloaded, null if there is none.</summary>
    public static void Request(string cardId, ArtKind kind, Action<Texture2D?> done)
    {
        if (!Enabled)
        {
            done(null);
            return;
        }

        var key = (cardId, kind);
        if (Loaded.TryGetValue(key, out var known))
        {
            done(known);
            return;
        }

        if (Waiting.TryGetValue(key, out var waiters))
        {
            waiters.Add(done);
            return;
        }

        if (LoadLocal(cardId, kind) is { } local)
        {
            Loaded[key] = local;
            done(local);
            return;
        }

        if (!CanDownload)
        {
            // A strip can be cut from a downloaded square picture.
            var fallback = kind == ArtKind.Tile ? LoadLocal(cardId, ArtKind.Art) : null;
            Loaded[key] = fallback;
            done(fallback);
            return;
        }

        Waiting[key] = new List<Action<Texture2D?>> { done };
        _ = DownloadAndDeliver(cardId, kind);
    }

    private static bool CanDownload => DownloadMissing && !DevDriver.Has("no-art-download");

    private static async Task DownloadAndDeliver(string cardId, ArtKind kind)
    {
        var ok = await DownloadAsync(cardId, kind);
        Callable.From(() =>
        {
            var key = (cardId, kind);
            var texture = ok ? LoadLocal(cardId, kind) : null;
            if (texture is null && kind == ArtKind.Tile)
                texture = LoadLocal(cardId, ArtKind.Art);
            Loaded[key] = texture;
            if (Waiting.Remove(key, out var waiters))
            {
                foreach (var waiter in waiters)
                    waiter(texture);
            }
        }).CallDeferred();
    }

    /// <summary>Downloads one picture into the cache. False if the server has none (tokens often don't) or it failed.</summary>
    public static async Task<bool> DownloadAsync(string cardId, ArtKind kind)
    {
        var (url, path) = kind == ArtKind.Art
            ? ($"{BaseUrl}/256x/{cardId}.jpg", Path.Combine(CacheDirectory, "256x", $"{cardId}.jpg"))
            : ($"{BaseUrl}/tiles/{cardId}.png", Path.Combine(CacheDirectory, "tiles", $"{cardId}.png"));
        if (File.Exists(path))
            return true;

        await Downloads.WaitAsync();
        try
        {
            using var response = await Http.GetAsync(url);
            if (!response.IsSuccessStatusCode)
                return false;

            var bytes = await response.Content.ReadAsByteArrayAsync();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".part";
            await File.WriteAllBytesAsync(temporary, bytes);
            File.Move(temporary, path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException or IOException)
        {
            GD.Print($"Art for {cardId} not downloaded: {e.Message}");
            return false;
        }
        finally
        {
            Downloads.Release();
        }
    }

    /// <summary>
    /// Downloads every missing picture of these cards (art and strips), a few at a time.
    /// Reports (done, total) on the way; returns how many pictures the server didn't have.
    /// </summary>
    public static async Task<int> DownloadAllAsync(IReadOnlyCollection<string> cardIds, Action<int, int> progress)
    {
        var jobs = cardIds.SelectMany(id => new[] { (id, ArtKind.Art), (id, ArtKind.Tile) }).ToList();
        var done = 0;
        var missing = 0;
        await Task.WhenAll(jobs.Select(async job =>
        {
            if (!await DownloadAsync(job.id, job.Item2))
                Interlocked.Increment(ref missing);
            var count = Interlocked.Increment(ref done);
            if (count % 20 == 0 || count == jobs.Count)
                Callable.From(() => progress(count, jobs.Count)).CallDeferred();
        }));

        // Pictures that were known missing may be there now.
        Callable.From(() => Loaded.Clear()).CallDeferred();
        return missing;
    }

    /// <summary>How many pictures are downloaded (for the menu).</summary>
    public static int CachedCount =>
        Directory.Exists(Path.Combine(CacheDirectory, "256x")) ? Directory.GetFiles(Path.Combine(CacheDirectory, "256x")).Length : 0;

    /// <summary>Forgets loaded pictures (after the settings change or new files were added).</summary>
    public static void Reset()
    {
        Loaded.Clear();
        _enabled = null;
        _download = null;
    }

    /// <summary>
    /// The picture from disk. A strip falls back to your own square picture (cropped), so a card
    /// with your own art never shows the downloaded one.
    /// </summary>
    private static Texture2D? LoadLocal(string cardId, ArtKind kind)
    {
        var places = kind == ArtKind.Tile
            ? new[] { "res://assets/art/tiles", "res://assets/art", Path.Combine(CustomDirectory, "tiles"), CustomDirectory, Path.Combine(CacheDirectory, "tiles") }
            : new[] { "res://assets/art", CustomDirectory, Path.Combine(CacheDirectory, "256x") };

        foreach (var place in places)
        {
            foreach (var extension in Extensions)
            {
                if (place.StartsWith("res://", StringComparison.Ordinal))
                {
                    var resource = $"{place}/{cardId}.{extension}";
                    if (ResourceLoader.Exists(resource) && GD.Load<Texture2D>(resource) is { } imported)
                        return imported;
                    continue;
                }

                var file = Path.Combine(place, $"{cardId}.{extension}");
                if (!File.Exists(file))
                    continue;

                var image = Image.LoadFromFile(file);
                if (image is null || image.IsEmpty())
                    continue;
                return ImageTexture.CreateFromImage(image);
            }
        }

        return null;
    }
}
