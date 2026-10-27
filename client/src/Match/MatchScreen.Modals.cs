using BrewStone.Client.Ui;
using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Hosting;
using Godot;

namespace BrewStone.Client.Match;

/// <summary>Overlays: mulligan, Discover/Adapt, Choose One, hotseat handoff, game over.</summary>
public partial class MatchScreen
{
    private const float ModalCardScale = 1.1f;

    private void RenderModals(GameView view)
    {
        if (_crash is not null)
        {
            RenderCrash();
            return;
        }

        if (_connectionLost is not null)
        {
            RenderConnectionLost();
            return;
        }

        if (_handoffPending)
        {
            RenderHandoff(view);
            return;
        }

        if (_prompt is { } prompt && prompt.Player == _viewer && _config.IsHuman(prompt.Player))
        {
            switch (prompt)
            {
                case MulliganPrompt mulligan:
                    RenderMulligan(mulligan, view);
                    return;
                case ChoicePrompt choice:
                    RenderChoice(choice, view);
                    return;
            }
        }

        _peekTable = false;
        if (view.Phase == GamePhase.Over)
            RenderGameOver(view);
    }

    /// <summary>A dark full-screen backdrop that eats clicks, with a title.</summary>
    private Control Backdrop(string title, float alpha = 0.82f)
    {
        var backdrop = new ColorRect
        {
            Color = new Color(0, 0, 0, alpha),
            Size = new Vector2(1920, 1080),
            MouseFilter = MouseFilterEnum.Stop,
        };
        _modal.AddChild(backdrop);

        var label = Palette.Placed(title, 34, new Vector2(0, 170), new Vector2(1920, 60), Palette.Selected, Palette.Bold, 6);
        backdrop.AddChild(label);
        return backdrop;
    }

    /// <summary>Lays out cards in a centered row and returns their widgets.</summary>
    private static List<Widget> CardRow(Control parent, IReadOnlyList<CardInfo> cards, float y, PlayerView owner, float scale = ModalCardScale)
    {
        var size = CardFace.BaseSize * scale;
        var spacing = size.X + 40;
        var left = 960 - (cards.Count * spacing - 40) / 2;
        var widgets = new List<Widget>();
        for (var i = 0; i < cards.Count; i++)
        {
            var widget = new Widget { Size = size, Position = new Vector2(left + i * spacing, y) };
            widget.AddChild(CardFace.Create(cards[i], scale, owner: owner));
            parent.AddChild(widget);
            widgets.Add(widget);
        }

        return widgets;
    }

    private void RenderMulligan(MulliganPrompt mulligan, GameView view)
    {
        // The same prompt comes again when the other player finishes their mulligan (or on a
        // refresh) as a new object: keep the marks unless the cards are different.
        if (_mulliganFor is not MulliganPrompt before || before.Player != mulligan.Player
            || !before.CardIds.SequenceEqual(mulligan.CardIds))
        {
            _mulliganFor = mulligan;
            _mulliganMarked.Clear();
        }

        var backdrop = Backdrop($"{view.Players[mulligan.Player].Name}: выберите карты для замены");
        backdrop.AddChild(Palette.Placed(
            mulligan.Player == view.CurrentPlayer ? "Вы ходите первым" : "Вы ходите вторым и получите «Монетку»",
            20, new Vector2(0, 230), new Vector2(1920, 30), Palette.TextDim, Palette.Condensed, 3));
        var rival = view.Players[1 - mulligan.Player];
        backdrop.AddChild(Palette.Placed($"Противник: {rival.Name} — {Texts.ClassName(rival.Class)}",
            22, new Vector2(0, 790), new Vector2(1920, 34), new Color("ffb38a"), Palette.Bold, 4));

        var widgets = CardRow(backdrop, mulligan.Cards, 300, view.Players[mulligan.Player]);
        for (var i = 0; i < widgets.Count; i++)
        {
            var id = mulligan.CardIds[i];
            var widget = widgets[i];
            if (_mulliganMarked.Contains(id))
            {
                widget.AddChild(Palette.Decor(Vector2.Zero, widget.Size, Palette.Box(new Color(0.6f, 0, 0, 0.45f), Palette.Error, 4, 16)));
                widget.AddChild(Palette.Placed("✖", 120, Vector2.Zero, widget.Size, Palette.Error, Palette.Bold, 8));
            }

            widget.Clicked += _ =>
            {
                if (!_mulliganMarked.Remove(id))
                    _mulliganMarked.Add(id);
                Render();
            };
        }

        var confirm = Palette.MakeButton(_mulliganMarked.Count == 0 ? "Оставить все" : $"Заменить ({_mulliganMarked.Count})", 24);
        confirm.Position = new Vector2(860, 680);
        confirm.Size = new Vector2(200, 60);
        confirm.Pressed += () =>
        {
            _connection.Send(new MulliganAnswer(_mulliganMarked.ToList()) { Player = mulligan.Player });
            _mulliganMarked.Clear();
        };
        backdrop.AddChild(confirm);
    }

    private void RenderChoice(ChoicePrompt choice, GameView view)
    {
        if (_peekTable)
        {
            var back = Palette.MakeButton("Вернуться к выбору", 22);
            back.Position = new Vector2(640, MiddleY - 30);
            back.Size = new Vector2(280, 60);
            back.Pressed += () =>
            {
                _peekTable = false;
                Render();
            };
            _modal.AddChild(back);
            return;
        }

        var title = choice.Kind switch
        {
            ChoiceKind.Adapt => "Адаптация",
            _ => "Раскопайте карту",
        };
        var backdrop = Backdrop(choice.SourceName.Length > 0 ? $"{title} ({choice.SourceName})" : title);
        var widgets = CardRow(backdrop, choice.Options, 300, view.Players[choice.Player]);
        for (var i = 0; i < widgets.Count; i++)
        {
            var index = i;
            widgets[i].Clicked += button =>
            {
                if (button == MouseButton.Left)
                    _connection.Send(new ChoiceAnswer(index) { Player = choice.Player });
            };
        }

        var peek = Palette.MakeButton("Посмотреть стол", 20);
        peek.Position = new Vector2(860, 690);
        peek.Size = new Vector2(200, 50);
        peek.Pressed += () =>
        {
            _peekTable = true;
            Render();
        };
        backdrop.AddChild(peek);
    }

    /// <summary>Choose One: pick an option before playing the card (no engine prompt, it's part of the play).</summary>
    private void ShowChooseOne(CardInfo source, IReadOnlyList<PlayOption> options, Action<int> chosen)
    {
        ClearChildren(_chooseLayer);
        var backdrop = new ColorRect { Color = new Color(0, 0, 0, 0.75f), Size = new Vector2(1920, 1080), MouseFilter = MouseFilterEnum.Stop };
        backdrop.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true })
                ClearChildren(_chooseLayer);
        };
        _chooseLayer.AddChild(backdrop);
        backdrop.AddChild(Palette.Placed($"{source.Name}: выберите эффект", 34, new Vector2(0, 170), new Vector2(1920, 60),
            Palette.Selected, Palette.Bold, 6));

        var cards = options.Select(o => o.Card ?? source).ToList();
        var widgets = CardRow(backdrop, cards, 300, View!.Me);
        for (var i = 0; i < widgets.Count; i++)
        {
            var index = i;
            if (!options[i].Playable)
            {
                widgets[i].Modulate = new Color(1, 1, 1, 0.4f);
                widgets[i].TooltipText = "Нет подходящих целей";
            }

            widgets[i].Clicked += button =>
            {
                if (button != MouseButton.Left || !options[index].Playable)
                    return;
                ClearChildren(_chooseLayer);
                chosen(index);
            };
        }

        backdrop.AddChild(Palette.Placed("ПКМ или клик мимо — отмена", 18, new Vector2(0, 700), new Vector2(1920, 30), Palette.TextDim, Palette.Condensed, 3));
    }

    private void RenderHandoff(GameView view)
    {
        var backdrop = Backdrop($"Ход игрока: {view.Players[_viewer].Name}", 1f);
        backdrop.AddChild(Palette.Placed("Передайте компьютер и нажмите, чтобы продолжить", 22, new Vector2(0, 250),
            new Vector2(1920, 40), Palette.TextDim, Palette.Condensed, 3));
        backdrop.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                _handoffPending = false;
                Render();
            }
        };
    }

    private void RenderGameOver(GameView view)
    {
        var title = view.Winner is { } winner ? $"Победа: {view.Players[winner].Name}!" : "Ничья!";
        var backdrop = Backdrop(title, 0.6f);
        if (view.CheatsUsed)
        {
            backdrop.AddChild(Palette.Placed("(в партии использовались читы)", 20, new Vector2(0, 230), new Vector2(1920, 30),
                Palette.TextDim, Palette.Condensed, 3));
        }

        var again = Palette.MakeButton("Ещё раз", 24);
        again.Position = new Vector2(740, 320);
        again.Size = new Vector2(200, 60);
        again.Pressed += Rematch;
        backdrop.AddChild(again);

        var menu = Palette.MakeButton("В меню", 24);
        menu.Position = new Vector2(980, 320);
        menu.Size = new Vector2(200, 60);
        menu.Pressed += GoToMenu;
        backdrop.AddChild(menu);

        var look = Palette.MakeButton("Посмотреть стол", 18);
        look.Position = new Vector2(860, 400);
        look.Size = new Vector2(200, 44);
        look.Pressed += () => ClearChildren(_modal);
        backdrop.AddChild(look);
    }

    private void RenderCrash()
    {
        var backdrop = Backdrop("Движок упал", 0.85f);
        var text = new RichTextLabel
        {
            Text = Texts.Escape(_crash ?? ""),
            BbcodeEnabled = true,
            Position = new Vector2(260, 250),
            Size = new Vector2(1400, 600),
            SelectionEnabled = true,
        };
        text.AddThemeFontSizeOverride("normal_font_size", 14);
        backdrop.AddChild(text);

        var menu = Palette.MakeButton("В меню", 24);
        menu.Position = new Vector2(860, 880);
        menu.Size = new Vector2(200, 60);
        menu.Pressed += GoToMenu;
        backdrop.AddChild(menu);
    }

    private void RenderConnectionLost()
    {
        var backdrop = Backdrop("Связь с сервером потеряна", 0.8f);
        backdrop.AddChild(Palette.Placed(_reconnecting ? "Подключаюсь…" : _connectionLost ?? "", 22, new Vector2(0, 240),
            new Vector2(1920, 40), Palette.TextDim, Palette.Condensed, 3));

        var retry = Palette.MakeButton("Переподключиться", 24);
        retry.Position = new Vector2(700, 320);
        retry.Size = new Vector2(260, 60);
        retry.Disabled = _reconnecting || _config.Network?.HostedServer is not null;
        retry.Pressed += Reconnect;
        backdrop.AddChild(retry);

        var menu = Palette.MakeButton("В меню", 24);
        menu.Position = new Vector2(990, 320);
        menu.Size = new Vector2(220, 60);
        menu.Pressed += GoToMenu;
        backdrop.AddChild(menu);
    }

    private async void Reconnect()
    {
        if (_config.Network is not { } network)
            return;

        _reconnecting = true;
        Render();
        try
        {
            await network.Client.ReconnectAsync();
            _connectionLost = null;
        }
        catch (Exception e)
        {
            _connectionLost = $"Не удалось подключиться: {e.Message}";
        }
        finally
        {
            _reconnecting = false;
            Render();
        }
    }

    private void GoToMenu()
    {
        _connection.Dispose();
        GetTree().ChangeSceneToFile("res://scenes/menu.tscn");
    }
}
