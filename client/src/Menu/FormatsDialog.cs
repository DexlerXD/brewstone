using BrewStone.Client.Ui;
using BrewStone.Engine.Decks;
using Godot;

namespace BrewStone.Client.Menu;

/// <summary>
/// The built-in formats in one window: which ones have their card data on this computer, with
/// buttons to download the data (and the card pictures) of one format or of all missing ones.
/// Formats of the same build share one data file.
/// </summary>
public partial class FormatsDialog : AcceptDialog
{
    private readonly List<Row> _rows = new();
    private readonly HashSet<string> _downloading = new();
    private Button _downloadMissing = null!;
    private Label _status = null!;

    /// <summary>Raised after the data of a build was downloaded.</summary>
    public event Action<string>? DataDownloaded;

    private sealed class Row
    {
        public required GameFormat Format { get; init; }

        public required Label State { get; init; }

        public required Button Data { get; init; }

        public required Button Art { get; init; }
    }

    public override void _Ready()
    {
        Title = "Форматы";
        OkButtonText = "Закрыть";

        var column = new VBoxContainer { CustomMinimumSize = new Vector2(1100, 0) };
        column.AddThemeConstantOverride("separation", 10);
        AddChild(column);

        column.AddChild(Palette.MakeLabel(
            "Каждому формату нужны данные карт его билда игры. Данные и картинки © Blizzard Entertainment, "
            + "скачиваются с HearthstoneJSON и хранятся только у вас.", 15, Palette.TextDim, Palette.Condensed));

        var grid = new GridContainer { Columns = 5 };
        grid.AddThemeConstantOverride("h_separation", 16);
        grid.AddThemeConstantOverride("v_separation", 8);
        column.AddChild(grid);
        foreach (var header in new[] { "Формат", "Патч", "Данные карт", "", "" })
            grid.AddChild(Palette.MakeLabel(header, 15, Palette.TextDim, Palette.Condensed));

        foreach (var format in GameFormat.BuiltIn)
        {
            var name = Palette.MakeLabel(format.Name, 17);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            grid.AddChild(name);
            grid.AddChild(Palette.MakeLabel($"{format.Patch}{(format.Date is { } date ? $" · {date}" : "")}", 15, Palette.TextDim));
            var state = Palette.MakeLabel("", 15);
            state.CustomMinimumSize = new Vector2(240, 0);
            grid.AddChild(state);

            var data = Palette.MakeButton("Скачать", 15);
            var art = Palette.MakeButton("Арты", 15);
            art.TooltipText = "Скачать картинки всех карт формата (с токенами и силами героя).";
            grid.AddChild(data);
            grid.AddChild(art);

            var row = new Row { Format = format, State = state, Data = data, Art = art };
            data.Pressed += () => DownloadData(CardDataStore.BuildOf(format));
            art.Pressed += () => DownloadArt(row);
            _rows.Add(row);
        }

        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 12);
        column.AddChild(bottom);
        _downloadMissing = Palette.MakeButton("Скачать данные всех форматов", 16);
        _downloadMissing.Pressed += DownloadMissing;
        bottom.AddChild(_downloadMissing);
        _status = Palette.MakeLabel("", 15, Palette.TextDim, Palette.Condensed);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        bottom.AddChild(_status);

        AboutToPopup += Refresh;
        Refresh();
    }

    /// <summary>Shows what's downloaded and what isn't.</summary>
    private void Refresh()
    {
        foreach (var row in _rows)
        {
            var build = CardDataStore.BuildOf(row.Format);
            var path = CardDataStore.PathFor(build);
            var has = File.Exists(path);
            var busy = _downloading.Contains(build);
            row.State.Text = busy ? $"билд {build}: скачиваю…"
                : has ? $"билд {build}: есть ({new FileInfo(path).Length / 1024} КБ)"
                : $"билд {build}: нет";
            row.State.AddThemeColorOverride("font_color", has ? Palette.Ready : busy ? Palette.TextDim : Palette.Error);
            row.Data.Text = has ? "Обновить" : "Скачать";
            row.Data.Disabled = busy;
            row.Art.Disabled = !has || _downloading.Contains("art");
        }

        var missing = MissingBuilds();
        _downloadMissing.Disabled = missing.Count == 0 || _downloading.Count > 0;
        _downloadMissing.Text = missing.Count == 0 ? "Данные всех форматов скачаны" : $"Скачать недостающие ({string.Join(", ", missing)})";
    }

    private List<string> MissingBuilds() =>
        GameFormat.BuiltIn.Select(CardDataStore.BuildOf).Distinct().Where(b => !CardDataStore.Has(b)).ToList();

    private async void DownloadMissing()
    {
        foreach (var build in MissingBuilds())
        {
            if (!await DownloadBuild(build))
                break;
        }
    }

    private async void DownloadData(string build) => await DownloadBuild(build);

    /// <returns>Whether the download worked.</returns>
    private async Task<bool> DownloadBuild(string build)
    {
        if (!_downloading.Add(build))
            return false;

        _status.Text = $"Скачиваю данные карт билда {build}…";
        Refresh();
        try
        {
            var (result, _) = await CardDataStore.DownloadAsync(build);
            if (IsInstanceValid(this))
                _status.Text = $"Билд {build}: {result.Converted} карт сохранено.";
            DataDownloaded?.Invoke(build);
            return true;
        }
        catch (Exception e)
        {
            if (IsInstanceValid(this))
                _status.Text = $"Не удалось скачать билд {build}: {e.Message}";
            return false;
        }
        finally
        {
            _downloading.Remove(build);
            if (IsInstanceValid(this))
                Refresh();
        }
    }

    /// <summary>Downloads the pictures of every card of a format (with tokens and heroes).</summary>
    private async void DownloadArt(Row row)
    {
        if (CardDataStore.TryLoad(row.Format, out var error) is not { } cards)
        {
            _status.Text = error ?? "";
            return;
        }

        var ids = cards.All.Where(c => row.Format.Sets.Count == 0 ? c.Collectible || c.IsImplemented : row.Format.Sets.Contains(c.Set))
            .Select(c => c.Id)
            .ToList();
        _downloading.Add("art");
        Refresh();
        try
        {
            var missing = await CardArt.DownloadAllAsync(ids, (done, total) =>
                Callable.From(() =>
                {
                    if (IsInstanceValid(_status))
                        _status.Text = $"{row.Format.Name}: картинки {done} из {total}…";
                }).CallDeferred());
            if (IsInstanceValid(this))
            {
                _status.Text = $"{row.Format.Name}: картинки скачаны, всего в кэше {CardArt.CachedCount}."
                               + (missing.Art > 0 ? $" Для {missing.Art} служебных карт картинок на сервере нет." : "");
            }
        }
        finally
        {
            _downloading.Remove("art");
            if (IsInstanceValid(this))
                Refresh();
        }
    }
}
