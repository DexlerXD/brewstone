using BrewStone.Client.Ui;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Hosting;
using Godot;

namespace BrewStone.Client.Match;

/// <summary>The right column: menu buttons, the game log and the debug panel.</summary>
public partial class MatchScreen
{
    private const float SidebarX = 1560;
    private const float SidebarWidth = 360;

    private LineEdit? _search;
    private ItemList? _results;
    private OptionButton? _debugTarget;
    private List<CardDefinition>? _debugCards;

    private void BuildSidebar()
    {
        var sidebar = new Panel { Position = new Vector2(SidebarX, 0), Size = new Vector2(SidebarWidth, 1080) };
        sidebar.AddThemeStyleboxOverride("panel", Palette.Box(Palette.PanelBg, Palette.TableLine, 2, 0));
        AddChild(sidebar);

        var column = new VBoxContainer { Position = new Vector2(12, 12), Size = new Vector2(SidebarWidth - 24, 1056) };
        column.AddThemeConstantOverride("separation", 8);
        sidebar.AddChild(column);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 8);
        column.AddChild(buttons);
        buttons.AddChild(SidebarButton("Меню", GoToMenu));
        buttons.AddChild(SidebarButton(_config.Network is null ? "Заново" : "Ещё партию", Rematch));
        buttons.AddChild(SidebarButton("Сдаться", () =>
        {
            if (_views is not null && _config.IsHuman(_viewer))
                _connection.Send(new ConcedeCommand { Player = _viewer });
        }));

        var speed = new OptionButton { TooltipText = "Пробел — пропустить анимацию" };
        speed.AddItem("Анимации: обычные");
        speed.AddItem("Анимации: быстрые");
        speed.AddItem("Без анимаций");
        speed.Select((int)Speed);
        speed.ItemSelected += index => Speed = (AnimationSpeed)(int)index;
        column.AddChild(speed);

        column.AddChild(Palette.MakeLabel("Журнал", 18, Palette.TextDim, Palette.Bold));
        _log = new RichTextLabel
        {
            BbcodeEnabled = true,
            ScrollFollowing = true,
            SelectionEnabled = true,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 200),
        };
        _log.AddThemeFontSizeOverride("normal_font_size", 14);
        _log.AddThemeFontSizeOverride("bold_font_size", 14);
        _log.AddThemeFontOverride("normal_font", Palette.Condensed);
        _log.AddThemeFontOverride("bold_font", Palette.CondensedBold);
        _log.AddThemeColorOverride("default_color", Palette.Text);
        column.AddChild(_log);

        if (_config.AllowCheats && _config.Cards is not null)
            BuildDebugPanel(column, _config.Cards);
    }

    private static Button SidebarButton(string text, Action action)
    {
        var button = Palette.MakeButton(text, 16);
        button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        button.CustomMinimumSize = new Vector2(0, 36);
        button.Pressed += action;
        return button;
    }

    private void BuildDebugPanel(VBoxContainer column, CardDatabase cards)
    {
        column.AddChild(new HSeparator());
        column.AddChild(Palette.MakeLabel("Отладка (читы)", 18, new Color("c58cff"), Palette.Bold));

        _debugCards = cards.All
            .Where(c => c.IsImplemented && !c.IsAwaitingData && c.Type != CardType.HeroPower
                        && !(c.Type == CardType.Hero && c.Cost == 0))
            .OrderByDescending(c => c.Collectible)
            .ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        _search = new LineEdit { PlaceholderText = "Карта: название или id", ClearButtonEnabled = true };
        _search.TextChanged += _ => RefreshSearch();
        column.AddChild(_search);

        _results = new ItemList { CustomMinimumSize = new Vector2(0, 190), SelectMode = ItemList.SelectModeEnum.Single };
        _results.AddThemeFontSizeOverride("font_size", 14);
        _results.AddThemeFontOverride("font", Palette.Condensed);
        _results.ItemActivated += _ => Debug(DebugAction.AddToHand);
        column.AddChild(_results);
        RefreshSearch();

        _debugTarget = new OptionButton();
        _debugTarget.AddItem("Себе");
        _debugTarget.AddItem("Противнику");
        column.AddChild(_debugTarget);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        column.AddChild(row);
        row.AddChild(SidebarButton("В руку", () => Debug(DebugAction.AddToHand)));
        row.AddChild(SidebarButton("На стол", () => Debug(DebugAction.Summon)));

        var row2 = new HBoxContainer();
        row2.AddThemeConstantOverride("separation", 6);
        column.AddChild(row2);
        row2.AddChild(SidebarButton("Мана 10", () => Debug(DebugAction.FillMana)));
        row2.AddChild(SidebarButton("Взять карту", () => Debug(DebugAction.Draw)));

        if (_config.Network is null)
        {
            var reveal = new CheckBox { Text = "Показывать обе руки", ButtonPressed = _config.RevealAll, FocusMode = FocusModeEnum.None };
            reveal.Toggled += on => _connection.RevealAll = on;
            column.AddChild(reveal);
        }
    }

    private void RefreshSearch()
    {
        if (_results is null || _debugCards is null || _search is null)
            return;

        _results.Clear();
        var query = _search.Text.Trim();
        var matches = _debugCards
            .Where(c => query.Length == 0
                        || c.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                        || c.Id.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Take(150);

        foreach (var card in matches)
        {
            var index = _results.AddItem($"{card.Name} ({card.Cost})  {card.Id}{(card.Collectible ? "" : "  токен")}");
            _results.SetItemMetadata(index, card.Id);
            _results.SetItemTooltip(index, Texts.OneLine(card.Text));
        }
    }

    private void Debug(DebugAction action)
    {
        if (_views is null)
            return;

        string? cardId = null;
        if (action is DebugAction.AddToHand or DebugAction.Summon)
        {
            var selected = _results?.GetSelectedItems();
            if (selected is null || selected.Length == 0)
            {
                ShowToast("Сначала выберите карту в списке.");
                return;
            }

            cardId = _results!.GetItemMetadata(selected[0]).AsString();
        }

        var target = _debugTarget?.Selected == 1 ? 1 - _viewer : _viewer;
        _connection.Send(new DebugCommand(action, cardId, target) { Player = _viewer });
    }

    private void ClearLog() => _log?.Clear();

    private void AppendLog(string line) => _log?.AppendText(line + "\n");
}
