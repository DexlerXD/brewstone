using BrewStone.Client.Ui;
using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;
using Godot;

namespace BrewStone.Client.Match;

/// <summary>Drawing the table: fixed layout on a 1920×1080 canvas (the window stretches it).</summary>
public partial class MatchScreen
{
    private const float TableWidth = 1560;
    private const float CenterX = 780;
    private const float OpponentHeroY = 205;
    private const float MyHeroY = 795;
    private const float OpponentBoardY = 385;
    private const float MyBoardY = 602;
    private const float MiddleY = 493;
    private const float HandScale = 0.68f;
    private const float OpponentHandScale = 0.38f;

    private Control _table = null!;
    private Control _dynamic = null!;
    private Control _floats = null!;
    private Control _previewLayer = null!;
    private Control _modal = null!;
    private Control _chooseLayer = null!;
    private Button _endTurn = null!;
    private Label _hint = null!;
    private Label _toast = null!;
    private Tween? _toastTween;
    private Label _banner = null!;
    private Tween? _bannerTween;
    private RichTextLabel _log = null!;

    private readonly HashSet<int> _mulliganMarked = new();
    private Prompt? _mulliganFor;
    private bool _peekTable;

    private void BuildLayout()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(new ColorRect { Color = Palette.Background, Size = new Vector2(4000, 3000), MouseFilter = MouseFilterEnum.Ignore });

        _table = new Control { Size = new Vector2(TableWidth, 1080), MouseFilter = MouseFilterEnum.Stop };
        _table.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } && _pending is not null)
            {
                CancelAction();
                Render();
            }
        };
        AddChild(_table);

        // The felt between the two hands, with the middle line.
        _table.AddChild(Palette.Decor(new Vector2(16, 118), new Vector2(TableWidth - 32, 760),
            Palette.Box(Palette.Table, Palette.TableLine, 4, 40)));
        _table.AddChild(Palette.Decor(new Vector2(60, MiddleY - 1), new Vector2(TableWidth - 300, 2),
            Palette.Box(Palette.TableLine, radius: 1)));

        _dynamic = new Control { Size = _table.Size, MouseFilter = MouseFilterEnum.Ignore };
        _table.AddChild(_dynamic);

        _endTurn = Palette.MakeButton("Конец хода", 20);
        _endTurn.Position = new Vector2(TableWidth - 210, MiddleY - 34);
        _endTurn.Size = new Vector2(180, 68);
        _endTurn.Pressed += OnEndTurn;
        _table.AddChild(_endTurn);

        _hint = Palette.MakeLabel("", 20, Palette.Selected, Palette.Bold, HorizontalAlignment.Center, outline: 4);
        _hint.Position = new Vector2(260, MiddleY - 20);
        _hint.Size = new Vector2(960, 40);
        _table.AddChild(_hint);

        BuildSidebar();

        _floats = new Control { Size = new Vector2(1920, 1080), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_floats);

        _toast = Palette.MakeLabel("", 22, Palette.Error, Palette.Bold, HorizontalAlignment.Center, outline: 5);
        _toast.Position = new Vector2(260, MiddleY - 70);
        _toast.Size = new Vector2(960, 40);
        _toast.Modulate = Colors.Transparent;
        _floats.AddChild(_toast);

        _banner = Palette.MakeLabel("", 40, Palette.Selected, Palette.Bold, HorizontalAlignment.Center, outline: 8);
        _banner.Position = new Vector2(160, MiddleY - 140);
        _banner.Size = new Vector2(1160, 60);
        _banner.Modulate = Colors.Transparent;
        _floats.AddChild(_banner);

        _theirArrow = new AimArrow { Visible = false };
        AddChild(_theirArrow);
        _myArrow = new AimArrow { Visible = false };
        AddChild(_myArrow);
        _magneticBeam = new MagneticBeam();
        AddChild(_magneticBeam);

        _previewLayer = new Control { Size = new Vector2(1920, 1080), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_previewLayer);

        _modal = new Control { Size = new Vector2(1920, 1080), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_modal);

        _chooseLayer = new Control { Size = new Vector2(1920, 1080), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_chooseLayer);
    }

    private void Render()
    {
        // While events play, the table stays as it was; it's drawn again when they're done.
        if (_animating)
            return;

        ClearChildren(_dynamic);
        ClearChildren(_modal);
        ClearChildren(_previewLayer);
        _characterWidgets.Clear();
        _handWidgets.Clear();
        _opponentHandRest.Clear();
        _aimHovered = null;
        _powerWidgets.Clear();
        _weaponWidgets.Clear();
        _crystalPanels.Clear();

        if (_views is null)
        {
            _hint.Text = _crash is null ? "Загрузка…" : "Движок упал — подробности в журнале.";
            _endTurn.Disabled = true;
            if (_crash is not null)
                RenderCrash();
            return;
        }

        var desired = ViewerFor(_views[0]);
        if (!_config.FixedViewer && _config.HandoffScreen && _views[0].Phase == GamePhase.Playing && _handoffShownFor != desired)
        {
            _handoffShownFor = desired;
            _handoffPending = true;
            CancelAction();
        }

        _viewer = desired;
        var view = View!;

        RenderSide(view.Opponent, top: true);
        RenderSide(view.Me, top: false);
        RenderHands(view);
        RenderControls(view);
        RenderModals(view);
        AnimateLayout();
        SpawnFloats();
    }

    #region Table

    private void RenderSide(PlayerView player, bool top)
    {
        var heroY = top ? OpponentHeroY : MyHeroY;

        var hero = HeroWidget.Create(player.Hero, player);
        hero.Position = new Vector2(CenterX, heroY) - HeroWidget.PortraitSize / 2;
        hero.Clicked += button => OnCharacterClicked(player.Hero, button);
        hero.SetGlow(CharacterGlow(player.Hero));
        if (_exploded.Contains(player.Hero.Id))
            hero.Modulate = new Color(1, 1, 1, 0); // blew up at the end of the game
        AddWidget(hero);
        _characterWidgets[player.Hero.Id] = hero;

        var power = HeroPowerWidget.Create(player.HeroPower, player);
        power.Position = new Vector2(CenterX + 104, heroY - 48);
        if (!top)
        {
            power.Clicked += OnHeroPowerClicked;
            power.SetGlow(_pending?.Kind == ActionKind.HeroPower ? Palette.Selected
                : CanAct && _mode == Mode.Idle && player.HeroPower.Usable ? Palette.Ready : null);
        }

        AddWidget(power);
        _powerWidgets[player.Index] = power;

        if (player.Weapon is { } weapon)
        {
            var weaponWidget = WeaponWidget.Create(weapon, player);
            weaponWidget.Position = new Vector2(CenterX - 104 - 104, heroY - 52);
            AddWidget(weaponWidget);
            _weaponWidgets[player.Index] = (weapon.Id, weaponWidget);
        }

        for (var i = 0; i < player.Secrets.Count; i++)
        {
            var secret = SecretWidget.Create(player.Secrets[i], player);
            secret.Position = new Vector2(CenterX - 250 - i * 44, heroY - 19);
            AddWidget(secret);
        }

        if (player.Quest is { } quest)
        {
            var questWidget = QuestWidget.Create(quest, player);
            questWidget.Position = new Vector2(CenterX - 276 - player.Secrets.Count * 44, heroY - 19);
            AddWidget(questWidget);
        }

        RenderInfo(player, top);
        RenderBoard(player, top ? OpponentBoardY : MyBoardY, choosingPosition: !top && _mode == Mode.ChoosingPosition);
    }

    private void RenderInfo(PlayerView player, bool top)
    {
        var y = top ? OpponentHeroY - 70 : MyHeroY - 70;
        var box = new VBoxContainer { Position = new Vector2(40, y), Size = new Vector2(420, 140), MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 2);
        _dynamic.AddChild(box);

        var turn = View!.CurrentPlayer == player.Index && View.Phase == GamePhase.Playing ? "  ◆ ходит" : "";
        box.AddChild(Palette.MakeLabel(player.Name + turn, 22, player.Index == _viewer ? new Color("9fd8ff") : new Color("ffb38a"), Palette.Bold, outline: 3));

        var mana = $"Мана: {player.Mana}/{player.MaxMana}";
        if (player.LockedMana > 0)
            mana += $"  (заблок. {player.LockedMana})";
        if (player.Overload > 0)
            mana += $"  (перегрузка {player.Overload})";
        box.AddChild(Palette.MakeLabel(mana, 18, new Color("8cc4ff"), Palette.Bold, outline: 2));

        var crystals = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        crystals.AddThemeConstantOverride("separation", 4);
        var panels = new List<Panel>();
        _crystalPanels[player.Index] = panels;
        for (var i = 0; i < 10; i++)
        {
            var color = i < player.Mana ? Palette.Mana
                : i < player.MaxMana - player.LockedMana ? new Color("23324a")
                : i < player.MaxMana ? new Color("6b2a2a")
                : new Color(0, 0, 0, 0.25f);
            var crystal = new Panel { CustomMinimumSize = new Vector2(20, 20), MouseFilter = MouseFilterEnum.Ignore, PivotOffset = new Vector2(10, 10) };
            crystal.AddThemeStyleboxOverride("panel", Palette.Box(color, Colors.Black, 1, 5));
            if (i >= player.MaxMana - player.LockedMana && i < player.MaxMana)
                crystal.AddChild(Palette.Placed("✖", 13, Vector2.Zero, new Vector2(20, 20), new Color("ff9a8a"), Palette.Bold, 2));
            crystals.AddChild(crystal);
            panels.Add(crystal);
        }

        box.AddChild(crystals);

        var stats = $"Колода: {player.DeckCount}   Рука: {player.Hand.Count}";
        if (player.SpellDamage > 0)
            stats += $"   Урон заклинаний +{player.SpellDamage}";
        if (player.Fatigue > 0)
            stats += $"   Усталость: {player.Fatigue}";
        if (player.CthunAttack is { } cthunAttack)
            stats += $"   К'Тун: {cthunAttack}/{player.CthunHealth}";
        box.AddChild(Palette.MakeLabel(stats, 16, Palette.TextDim, Palette.Condensed, outline: 2));
    }

    private void RenderBoard(PlayerView player, float centerY, bool choosingPosition)
    {
        var count = player.Board.Count;
        var spacing = choosingPosition ? 182f : 146f;
        // A minion card dragged over our board opens a gap where it would go.
        var gap = player.Index == _viewer && !choosingPosition && _drag?.Card.MagneticTargets.Count is not > 0 ? _dragSlot : null;
        var slots = count + (gap is null ? 0 : 1);
        var width = slots * spacing - (spacing - MinionWidget.TokenSize.X);
        var left = CenterX - width / 2;

        for (var i = 0; i < count; i++)
        {
            var minion = player.Board[i];
            var widget = MinionWidget.Create(minion, player);
            var slot = gap is { } g && i >= g ? i + 1 : i;
            widget.Position = new Vector2(left + slot * spacing, centerY - MinionWidget.TokenSize.Y / 2);
            widget.Clicked += button => OnCharacterClicked(minion, button);
            widget.SetGlow(CharacterGlow(minion));
            AddWidget(widget);
            _characterWidgets[minion.Id] = widget;
        }

        if (!choosingPosition)
            return;

        for (var slot = 0; slot <= count; slot++)
        {
            var x = count == 0 ? CenterX : left + slot * spacing - (spacing - MinionWidget.TokenSize.X) / 2;
            var index = slot;
            var button = new Widget { Size = new Vector2(36, 150), Position = new Vector2(x - 18, centerY - 75) };
            button.AddChild(Palette.Decor(Vector2.Zero, button.Size, Palette.Box(new Color(1, 0.88f, 0.3f, 0.35f), Palette.Selected, 2, 10)));
            button.AddChild(Palette.Placed("▼", 22, Vector2.Zero, button.Size, Palette.Selected, Palette.Bold, 3));
            button.TooltipText = slot < count && _pending?.MagneticTargets.Contains(player.Board[slot].Id) == true
                ? "Магнетизм: прикрепить к механизму справа" : "Поставить отдельное существо";
            button.Clicked += mouse =>
            {
                if (mouse == MouseButton.Left)
                    OnSlotClicked(index);
                else
                {
                    CancelAction();
                    Render();
                }
            };
            _dynamic.AddChild(button);
        }
    }

    private void RenderHands(GameView view)
    {
        // Opponent's hand: small, along the top edge.
        var opponent = view.Opponent;
        var smallSize = CardFace.BaseSize * OpponentHandScale;
        var smallSpacing = Math.Min(smallSize.X + 6, 1100f / Math.Max(1, opponent.Hand.Count));
        var smallLeft = CenterX - (opponent.Hand.Count - 1) * smallSpacing / 2 - smallSize.X / 2;
        for (var i = 0; i < opponent.Hand.Count; i++)
        {
            var card = opponent.Hand[i];
            var widget = HandCardWidget.Create(card, OpponentHandScale, opponent);
            widget.Position = new Vector2(smallLeft + i * smallSpacing, 6);
            AddWidget(widget);
            _handWidgets[card.Id] = widget;
            _opponentHandRest[card.Id] = widget.Position;
        }

        // Own hand along the bottom.
        var me = view.Me;
        var size = CardFace.BaseSize * HandScale;
        var spacing = Math.Min(size.X + 6, 1400f / Math.Max(1, me.Hand.Count));
        var left = CenterX - (me.Hand.Count - 1) * spacing / 2 - size.X / 2;
        for (var i = 0; i < me.Hand.Count; i++)
        {
            var card = me.Hand[i];
            var widget = HandCardWidget.Create(card, HandScale, me);
            widget.Position = new Vector2(left + i * spacing, 1080 - size.Y - 8);
            widget.Clicked += button => OnHandCardClicked(card, button);
            widget.DragPressed += () => OnHandCardPressed(card);
            if (_drag is { Ghost: not null } dragged && dragged.Card.Id == card.Id)
                widget.Visible = false; // it's under the mouse
            widget.Highlight(_pending is { Kind: ActionKind.PlayCard } pending && pending.SourceId == card.Id ? Palette.Selected
                : CanAct && _mode == Mode.Idle && card.Playable ? (card.ConditionalEffectActive ? new Color(1f, 0.48f, 0.08f) : Palette.Ready) : null);
            if (_pending is { Kind: ActionKind.PlayCard } p && p.SourceId == card.Id)
            {
                widget.Position -= new Vector2(0, 26);
                if (_mode == Mode.ChoosingTarget)
                {
                    // Aiming: the card is held up over the table, the arrow comes from it.
                    widget.PivotOffset = widget.Size / 2;
                    widget.Scale = Vector2.One * 1.25f;
                    widget.Position = new Vector2(230, MyBoardY - 20) - widget.Size / 2;
                    widget.ZIndex = 10;
                }
            }
            AddWidget(widget);
            // A card under the mouse rises a little.
            var resting = widget.Position;
            widget.MouseEntered += () =>
            {
                if (!_animating && IsInstanceValid(widget))
                    widget.Position = resting - new Vector2(0, 16);
            };
            widget.MouseExited += () =>
            {
                if (!_animating && IsInstanceValid(widget))
                    widget.Position = resting;
            };
            _handWidgets[card.Id] = widget;
        }
    }

    private Color? CharacterGlow(CharacterView character)
    {
        if (_dragMagneticTarget == character.Id)
            return Palette.Selected;
        if (_drag?.Card.MagneticTargets.Contains(character.Id) == true)
            return Palette.Targetable;
        if (_mode == Mode.ChoosingPosition && _pending?.MagneticTargets.Contains(character.Id) == true)
            return Palette.Targetable;

        if (_mode == Mode.ChoosingTarget && _pending is not null)
        {
            if (_pending.Kind == ActionKind.Attack && _pending.SourceId == character.Id)
                return Palette.Selected;
            return _pending.Targeting.Targets.Contains(character.Id) ? Palette.Targetable : null;
        }

        return CanAct && _mode == Mode.Idle && character.Owner == _viewer && character.CanAttack && character.AttackTargets.Count > 0
            ? Palette.Ready
            : null;
    }

    private void RenderControls(GameView view)
    {
        _endTurn.Disabled = !CanAct;
        _endTurn.Text = view.Phase == GamePhase.Over ? "Конец игры"
            : view.IsMyTurn ? "Конец хода"
            : _config.HasBot ? "Ходит бот" : "Ход соперника";

        var nothingLeft = CanAct
                          && view.Me.Hand.All(c => !c.Playable)
                          && !view.Me.HeroPower.Usable
                          && (!view.Me.Hero.CanAttack || view.Me.Hero.AttackTargets.Count == 0)
                          && view.Me.Board.All(m => !m.CanAttack || m.AttackTargets.Count == 0);
        // Nothing left to do: the button glows green and gently pulses.
        if (nothingLeft && _endTurnPulse is null)
        {
            _endTurn.PivotOffset = _endTurn.Size / 2;
            _endTurnPulse = _endTurn.CreateTween().SetLoops();
            _endTurnPulse.TweenProperty(_endTurn, "modulate", new Color(0.7f, 1.5f, 0.7f), 0.6).SetTrans(Tween.TransitionType.Sine);
            _endTurnPulse.Parallel().TweenProperty(_endTurn, "scale", Vector2.One * 1.05f, 0.6).SetTrans(Tween.TransitionType.Sine);
            _endTurnPulse.TweenProperty(_endTurn, "modulate", new Color(0.6f, 1.15f, 0.6f), 0.6).SetTrans(Tween.TransitionType.Sine);
            _endTurnPulse.Parallel().TweenProperty(_endTurn, "scale", Vector2.One, 0.6).SetTrans(Tween.TransitionType.Sine);
        }
        else if (!nothingLeft && _endTurnPulse is not null)
        {
            _endTurnPulse.Kill();
            _endTurnPulse = null;
            _endTurn.Modulate = Colors.White;
            _endTurn.Scale = Vector2.One;
        }

        _hint.Text = _crash is not null ? "Движок упал — подробности в журнале."
            : view.Phase == GamePhase.Over ? ""
            : _prompt is not null && (_prompt.Player != _viewer || !_config.IsHuman(_prompt.Player)) ? $"Ждём выбора: {view.Players[_prompt.Player].Name}"
            : _dragMagneticTarget is not null ? "Отпустите карту — магнетизм"
            : _drag?.Card.MagneticTargets.Count > 0 ? "На механизм или слева от него — слияние; справа — отдельное существо"
            : _mode == Mode.ChoosingPosition && _pending?.MagneticTargets.Count > 0 ? "Выберите место или механизм для слияния  (ПКМ — отмена)"
            : _mode == Mode.ChoosingPosition ? "Выберите место на столе  (ПКМ — отмена)"
            : _mode == Mode.ChoosingTarget && _pending?.Kind == ActionKind.Attack ? "Кого атаковать?  (ПКМ — отмена)"
            : _mode == Mode.ChoosingTarget ? "Выберите цель  (ПКМ — отмена)"
            : !view.IsMyTurn && _config.HasBot ? "Ходит бот…"
            : "";
    }

    private void AddWidget(Widget widget)
    {
        _dynamic.AddChild(widget);
        if (widget.Preview is not null)
        {
            widget.MouseEntered += () => ShowPreview(widget);
            widget.MouseExited += () => ClearChildren(_previewLayer);
        }
    }

    private void ShowPreview(Widget widget)
    {
        ClearChildren(_previewLayer);
        if (_mode == Mode.ChoosingTarget)
            return; // the arrow and the highlight are enough; a big card would cover the targets
        if (widget.Preview?.Invoke() is not { } preview)
            return;

        // The card in the preview leans towards the mouse (see UpdateTilt).
        if (FindCard(preview) is { } face)
        {
            var tilt = TiltView.Wrap(face);
            if (face == preview)
                preview = tilt;
            _tilt = (tilt, widget);
        }

        var center = widget.GetGlobalRect().GetCenter();
        var x = center.X < CenterX ? center.X + widget.Size.X / 2 + 30 : center.X - widget.Size.X / 2 - 30 - preview.Size.X;
        x = Math.Clamp(x, 10, 1910 - preview.Size.X);
        var y = Math.Clamp(center.Y - preview.Size.Y / 2, 10, 1070 - preview.Size.Y);
        preview.Position = new Vector2(x, y);
        _previewLayer.AddChild(preview);
    }

    private (TiltView View, Widget Source)? _tilt;

    /// <summary>Where the other player's cards in hand rest (one of them may be lifted, see ShowTheirHeldCard).</summary>
    private readonly Dictionary<int, Vector2> _opponentHandRest = new();
    private Tween? _endTurnPulse;

    private static CardFace? FindCard(Node node)
    {
        if (node is CardFace face)
            return face;
        foreach (var child in node.GetChildren())
        {
            if (FindCard(child) is { } found)
                return found;
        }

        return null;
    }

    /// <summary>The previewed card leans the way the mouse is on the thing it previews.</summary>
    private void UpdateTilt()
    {
        if (_tilt is not { } tilt || !IsInstanceValid(tilt.View) || !IsInstanceValid(tilt.Source))
        {
            _tilt = null;
            return;
        }

        var rect = tilt.Source.GetGlobalRect();
        var mouse = GetGlobalMousePosition();
        var lean = (mouse - rect.GetCenter()) / (rect.Size / 2);
        tilt.View.Lean(lean);
    }

    #endregion

    #region Effects

    /// <summary>Damage and healing numbers floating up from the characters that got them.</summary>
    private void SpawnFloats()
    {
        var perTarget = new Dictionary<int, int>();
        foreach (var e in _newEvents)
        {
            switch (e)
            {
                case DamageDealt d:
                    Float(d.TargetId, $"−{d.Amount}", Palette.Damaged);
                    break;
                case Healed h:
                    Float(h.TargetId, $"+{h.Amount}", Palette.Buffed);
                    break;
                case ArmorGained a when _views is not null:
                    Float(_views[0].Players[a.PlayerIndex].Hero.Id, $"+{a.Amount} броня", Palette.ArmorColor);
                    break;
                case CharacterBuffed b when b.Attack != 0 || b.Health != 0:
                    Float(b.CharacterId, $"{Signed(b.Attack)}/{Signed(b.Health)}", Palette.Selected);
                    break;
                case SecretRevealed s:
                    ShowBanner($"Секрет: {CardName(s.CardDefinitionId)}!");
                    break;
                case SpellCountered s:
                    ShowBanner($"{CardName(s.CardDefinitionId)} отменено!");
                    break;
                case TurnStarted t when _views is not null && _config.IsHuman(t.PlayerIndex):
                    ShowBanner(_config.FixedViewer ? "Ваш ход" : $"Ход: {_views[0].Players[t.PlayerIndex].Name}");
                    break;
            }
        }

        _newEvents.Clear();

        void Float(int id, string text, Color color)
        {
            if (!_characterWidgets.TryGetValue(id, out var widget))
                return;

            var index = perTarget.GetValueOrDefault(id);
            perTarget[id] = index + 1;
            var label = Palette.MakeLabel(text, 34, color, Palette.Bold, HorizontalAlignment.Center, outline: 7);
            label.Size = new Vector2(220, 50);
            label.Position = widget.GetGlobalRect().GetCenter() - label.Size / 2 + new Vector2(0, -10 + index * 34);
            _floats.AddChild(label);

            var tween = label.CreateTween();
            tween.TweenInterval(0.35 + index * 0.15);
            tween.Parallel().TweenProperty(label, "position:y", label.Position.Y - 60, 1.3).SetDelay(0.35);
            tween.Parallel().TweenProperty(label, "modulate:a", 0.0, 1.0).SetDelay(0.75);
            tween.TweenCallback(Callable.From(label.QueueFree));
        }
    }

    private static string Signed(int value) => value >= 0 ? $"+{value}" : value.ToString();

    private string CardName(string id) =>
        _config.Cards?.TryGet(id, out var card) == true ? card!.Name : _connection.CardName(id) ?? id;

    private void ShowToast(string text)
    {
        _toast.Text = text;
        _toast.Modulate = Colors.White;
        _toastTween?.Kill();
        _toastTween = _toast.CreateTween();
        _toastTween.TweenInterval(1.8);
        _toastTween.TweenProperty(_toast, "modulate:a", 0.0, 0.6);
    }

    private void ShowBanner(string text, bool small = false)
    {
        _banner.Text = text;
        _banner.AddThemeFontSizeOverride("font_size", small ? 26 : 40);
        _banner.Modulate = Colors.White;
        _bannerTween?.Kill();
        _bannerTween = _banner.CreateTween();
        _bannerTween.TweenInterval(1.2);
        _bannerTween.TweenProperty(_banner, "modulate:a", 0.0, 0.6);
    }

    #endregion

    private static void ClearChildren(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            node.RemoveChild(child);
            child.QueueFree();
        }
    }
}
