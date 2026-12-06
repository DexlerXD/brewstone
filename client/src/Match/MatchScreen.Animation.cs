using BrewStone.Client.Menu;
using BrewStone.Client.Ui;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;
using Godot;

namespace BrewStone.Client.Match;

/// <summary>How fast the table plays what happened (setting in the sidebar).</summary>
public enum AnimationSpeed
{
    Normal,
    Fast,
    Off,
}

/// <summary>
/// The animation queue. Updates from the game are played one after the other: the events of an
/// update are shown step by step on the table as it was (a card flies out of the hand, a minion
/// lunges at its target, numbers pop up, the dead fade away), then the table is drawn as the
/// update says it is now, and whatever moved slides to its new place (FLIP: from where it was
/// drawn last time). The final picture always comes from the game's view, so an animation can
/// never leave the table wrong. While the queue plays, the player can't act; Space skips it.
/// </summary>
public partial class MatchScreen
{
    private const double StepPause = 0.08;

    private readonly Queue<SessionUpdate> _queue = new();
    private bool _animating;

    /// <summary>An update is being played (set a moment before <see cref="_animating"/>, which stops drawing).</summary>
    private bool _queueBusy;
    private bool _skipping;
    private int _animationEpoch;

    /// <summary>Hand cards drawn last time, by card id (both hands).</summary>
    private readonly Dictionary<int, Widget> _handWidgets = new();

    /// <summary>Hero Power widgets by player index.</summary>
    private readonly Dictionary<int, Widget> _powerWidgets = new();

    /// <summary>Where things were drawn last time, for sliding them to their new place.</summary>
    private Dictionary<int, Vector2> _lastBoard = new();

    private Dictionary<int, Vector2> _lastHand = new();
    private int _lastViewer = -1;


    private Control? _bigCard;

    /// <summary>The "who plays whom" intro was shown for this game.</summary>
    private bool _introDone;

    /// <summary>Both heroes, face to face, before the mulligan (like Hearthstone's intro).</summary>
    private async Task IntroAsync(IReadOnlyList<GameView> views)
    {
        var epoch = _animationEpoch;
        _queueBusy = true;
        _animating = true;

        var me = _config.FixedViewer ? _config.LocalPlayer : 0;
        var layer = new Control { Size = new Vector2(1920, 1080), MouseFilter = MouseFilterEnum.Stop };
        AddChild(layer);
        layer.AddChild(new ColorRect { Color = new Color(0.05f, 0.04f, 0.03f, 0.92f), Size = layer.Size, MouseFilter = MouseFilterEnum.Ignore });

        Control Side(PlayerView player, bool left)
        {
            const float scale = 1.6f;
            var size = CardFace.BaseSize * scale;
            var side = new Control { Size = new Vector2(size.X + 200, size.Y + 120), MouseFilter = MouseFilterEnum.Ignore };
            var face = CardFace.Create(player.Hero.Card, scale);
            face.Position = new Vector2(100, 0);
            side.AddChild(face);
            var color = player.Index == me ? new Color("9fd8ff") : new Color("ffb38a");
            side.AddChild(Palette.Placed(player.Name, 34, new Vector2(0, size.Y + 10), new Vector2(side.Size.X, 46), color, Palette.Bold, 6));
            side.AddChild(Palette.Placed(Texts.ClassName(player.Class), 24, new Vector2(0, size.Y + 58), new Vector2(side.Size.X, 34),
                Palette.TextDim, Palette.Bold, 4));
            var y = 540 - side.Size.Y / 2;
            side.Position = new Vector2(left ? -side.Size.X : 1920, y);
            layer.AddChild(side);
            var tween = Animate(side);
            tween.TweenProperty(side, "position", new Vector2(left ? 260 : 1920 - 260 - side.Size.X, y), 0.45)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            return side;
        }

        var players = views[me].Players;
        Side(players[me], left: true);
        Side(players[1 - me], left: false);
        var versus = Palette.Placed("VS", 110, new Vector2(760, 470), new Vector2(400, 140), Palette.Selected, Palette.Bold, 12);
        versus.PivotOffset = versus.Size / 2;
        versus.Scale = Vector2.Zero;
        layer.AddChild(versus);
        var pop = Animate(versus);
        pop.TweenInterval(0.35);
        pop.TweenProperty(versus, "scale", Vector2.One, 0.3).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        var first = views[me].CurrentPlayer == me ? "Вы ходите первым" : $"Первым ходит {players[1 - me].Name}";
        if (!_config.FixedViewer)
            first = $"Первым ходит {players[views[me].CurrentPlayer].Name}";
        layer.AddChild(Palette.Placed(first, 26, new Vector2(0, 980), new Vector2(1920, 40), Palette.Text, Palette.Bold, 4));

        await Wait(2.4);
        var fade = layer.CreateTween();
        fade.TweenProperty(layer, "modulate:a", 0.0, 0.35);
        fade.TweenCallback(Callable.From(layer.QueueFree));

        if (epoch != _animationEpoch)
            return;
        _animating = false;
        _queueBusy = false;
        _skipping = false;
    }

    private static AnimationSpeed? _speedSetting;

    public static AnimationSpeed Speed
    {
        get => _speedSetting ??= (AnimationSpeed)Math.Clamp(Settings.Load().GetValue("ui", "animations", 0).AsInt32(), 0, 2);
        set
        {
            _speedSetting = value;
            Settings.Update(c => c.SetValue("ui", "animations", (int)value));
        }
    }

    /// <summary>Time scale: faster when set so, and faster still while updates pile up (a quick bot).</summary>
    private float TimeScale => (Speed == AnimationSpeed.Fast ? 2f : 1f) * (1f + Math.Min(_queue.Count, 6) * 0.35f);

    private bool AnimationsOn => Speed != AnimationSpeed.Off && !_skipping;

    /// <summary>Queues an update; <see cref="PumpQueue"/> plays them in order.</summary>
    private void Enqueue(SessionUpdate update) => _queue.Enqueue(update);

    /// <returns>True if something changed and the table needs drawing.</returns>
    private bool PumpQueue()
    {
        var changed = false;
        while (!_animating && _queue.Count > 0)
        {
            // Before the first mulligan: who plays whom.
            if (!_introDone && _queue.Peek() is PromptUpdate { Prompt: MulliganPrompt } first)
            {
                _introDone = true;
                if (Speed != AnimationSpeed.Off)
                {
                    _ = IntroAsync(first.Views.Count == 1 ? new[] { first.Views[0], first.Views[0] } : first.Views);
                    return changed;
                }
            }

            var update = _queue.Dequeue();
            if (update is EventsUpdate events && _views is not null && Speed != AnimationSpeed.Off && HasAnimations(events))
            {
                _ = PlayAsync(events);
                return changed;
            }

            Handle(update);
            changed = true;
        }

        return changed;
    }

    private static bool HasAnimations(EventsUpdate update) =>
        update.Events.Any(e => e is CardPlayed or MinionMagnetized or WeaponDestroyed or CharacterFrozen or CharacterThawed or MinionSilenced
            or StealthLost or FatigueDamage or GameOver or DivineShieldLost or MinionSummoned or CardDiscarded or CardBuffedInHand or CardAddedToHand or CardCastWhenDrawn or CardBurned or CardDestroyed or CardShuffledIntoDeck or MinionTransformed or AttackDeclared or DamageDealt or Healed or MinionDied or HeroPowerUsed
            or StartingHeroPowerChanged or SecretRevealed or SpellCastByEffect or BattlecryRepeated or ArmorGained or CharacterBuffed or SpellCountered);

    /// <summary>Forgets the queue and whatever is playing (new game, back to the menu).</summary>
    private void ResetAnimations()
    {
        _animationEpoch++;
        _queue.Clear();
        _introDone = false;
        _exploded.Clear();
        _lastMana.Clear();
        _lastWeapon.Clear();
        _animating = false;
        _queueBusy = false;
        _skipping = false;
        _lastBoard = new Dictionary<int, Vector2>();
        _lastHand = new Dictionary<int, Vector2>();
        _lastViewer = -1;
        if (_floats is not null)
        {
            foreach (var child in _floats.GetChildren())
            {
                if (child != _toast && child != _banner)
                    child.QueueFree();
            }
        }
    }

    /// <summary>Plays one update's events on the current table, then draws the new one.</summary>
    private async Task PlayAsync(EventsUpdate update)
    {
        var epoch = _animationEpoch;
        CancelAction();
        if (update.Events.Any(e => e is MulliganDone)) _prompts = Array.Empty<Prompt>();
        _queueBusy = true; // CanAct is false from here: the table is drawn without highlights
        Render();
        _animating = true;
        ClearChildren(_previewLayer);
        HideBigCard();
        StartLiveBoard();

        var views = update.Views.Count == 1 ? new[] { update.Views[0], update.Views[0] } : update.Views;
        foreach (var line in LogLines(update, views))
            AppendLog(line);

        try
        {
            var events = update.Events;
            _stats = update.Stats;
            _statsApplied = -1;
            for (var i = 0; i < events.Count && epoch == _animationEpoch; i++)
            {
                // The table catches up with everything before this event.
                ApplyStatsUpTo(i - 1);
                _eventIndex = i;
                switch (events[i])
                {
                    case CardPlayed played:
                        var fusion = events.OfType<MinionMagnetized>().FirstOrDefault(m => m.MagneticCardId == played.CardId);
                        if (fusion is not null) await MagneticPlayStep(fusion);
                        else await PlayCardStep(played, views);
                        break;
                    case MinionSummoned summoned:
                        await SummonStep(summoned, views);
                        break;
                    case MinionReturnedToHand returned:
                        Forget(new[] { (returned.PlayerIndex, returned.MinionId) });
                        if (_characterWidgets.TryGetValue(returned.MinionId, out var leaving))
                            leaving.Visible = false;
                        break;
                    case MinionRemoved removed:
                        Forget(new[] { (removed.PlayerIndex, removed.MinionId) });
                        if (_characterWidgets.TryGetValue(removed.MinionId, out var removedWidget))
                            removedWidget.Visible = false;
                        break;
                    case MinionTransformed transformed:
                        await TransformStep(transformed, views);
                        break;
                    case SpellCastByEffect cast:
                        _origin = BigCardCenter;
                        await ShowCardStep(cast.CardDefinitionId, cast.TargetId is null ? 0.7 : 0.4, owner: cast.PlayerIndex);
                        if (cast.TargetId is { } castAt && HeroCenter(cast.PlayerIndex) is { } caster)
                            await Projectile(caster, castAt, _config.Cards?.TryGet(cast.CardDefinitionId, out var cast2) == true ? cast2 : null);
                        break;
                    case BattlecryRepeated cry:
                        _origin = BigCardCenter;
                        await ShowCardStep(cry.CardDefinitionId, cry.TargetId is null ? 0.7 : 0.4, owner: cry.PlayerIndex);
                        if (cry.TargetId is { } cryTarget && (CenterOf(cry.SourceId) ?? HeroCenter(cry.PlayerIndex)) is { } crySource)
                            await Projectile(crySource, cryTarget, _config.Cards?.TryGet(cry.CardDefinitionId, out var cryCard) == true ? cryCard : null);
                        break;
                    case AttackDeclared attack:
                        _origin = CenterOf(attack.AttackerId) ?? _origin;
                        await AttackStep(attack);
                        break;
                    case StartingHeroPowerChanged change:
                        await StartingPowerStep(change, views);
                        break;
                    case HeroPowerUsed power:
                        if (_powerWidgets.TryGetValue(power.PlayerIndex, out var powerWidget))
                            _origin = powerWidget.GetGlobalRect().GetCenter();
                        await HeroPowerStep(power);
                        break;
                    case EffectTriggered triggered:
                        // Deathrattles, triggers: cards they give come from that minion.
                        _origin = CenterOf(triggered.SourceId) ?? _origin;
                        break;
                    case CardAddedToHand added when _origin is { } from:
                        _addedFrom[added.CardId] = from;
                        break;
                    case WeaponDestroyed destroyed:
                        await BreakWeaponStep(destroyed);
                        break;
                    case WeaponDurabilityLost lost when _weaponWidgets.Values.FirstOrDefault(w => w.Id == lost.WeaponId).Widget is { } worn
                                                         && IsInstanceValid(worn):
                        Flash(worn, new Color(1, 0.4f, 0.3f, 0.5f));
                        break;
                    case CardBurned burned:
                        await BurnStep(burned.PlayerIndex, burned.CardDefinitionId, null);
                        break;
                    case CardDiscarded:
                    {
                        var discarded = new List<CardDiscarded>();
                        while (i < events.Count && events[i] is CardDiscarded or EffectTriggered)
                        {
                            if (events[i] is CardDiscarded d)
                                discarded.Add(d);
                            i++;
                        }

                        i--;
                        await DiscardStep(discarded);
                        break;
                    }
                    case CardBuffedInHand:
                    {
                        var buffed = new List<CardBuffedInHand>();
                        while (i < events.Count && events[i] is CardBuffedInHand or EffectTriggered)
                        {
                            if (events[i] is CardBuffedInHand b)
                                buffed.Add(b);
                            i++;
                        }

                        i--;
                        await HandBuffStep(buffed);
                        break;
                    }
                    case CardDestroyed destroyed:
                        await BurnStep(destroyed.PlayerIndex, destroyed.CardDefinitionId,
                            destroyed.FromHand && _handWidgets.TryGetValue(destroyed.CardId, out var inHand) ? inHand : null);
                        break;
                    case CardShuffledIntoDeck:
                    {
                        var shuffled = new List<CardShuffledIntoDeck>();
                        while (i < events.Count && events[i] is CardShuffledIntoDeck or EffectTriggered)
                        {
                            if (events[i] is CardShuffledIntoDeck s)
                                shuffled.Add(s);
                            i++;
                        }

                        i--;
                        await ShuffleStep(shuffled);
                        break;
                    }
                    case SecretRevealed secret:
                        ShowBanner($"Секрет: {CardName(secret.CardDefinitionId)}!");
                        await ShowCardStep(secret.CardDefinitionId, 0.9, secret.CreatedBy, secret.PlayerIndex);
                        break;
                    case CharacterFrozen frozen:
                        await FreezeStep(frozen.CharacterId);
                        break;
                    case CharacterThawed thawed:
                        ThawStep(thawed.CharacterId);
                        break;
                    case MinionSilenced silenced:
                        await SilenceStep(silenced.MinionId);
                        break;
                    case StealthLost revealed when CenterOf(revealed.MinionId) is { } at:
                        Flash(_characterWidgets[revealed.MinionId], new Color(1, 1, 1, 0.6f));
                        Burst(at, new Color(0.75f, 0.7f, 0.9f), 18, 0.7f);
                        await Wait(0.25);
                        break;
                    case KeywordsGained gained when gained.Keywords.Contains("Stealth") && _characterWidgets.TryGetValue(gained.MinionId, out var hiding):
                        await FadeIntoStealth(hiding);
                        break;
                    case FatigueDamage fatigue:
                        await FatigueStep(fatigue);
                        break;
                    case GameOver over:
                        await GameOverStep(over, views);
                        break;
                    case SpellCountered countered:
                        ShowBanner($"{CardName(countered.CardDefinitionId)} отменено!");
                        await Wait(0.6);
                        break;
                    case CardCastWhenDrawn cast:
                        _origin = BigCardCenter;
                        await ShowCardStep(cast.CardDefinitionId, 0.6, owner: cast.PlayerIndex);
                        break;
                    case TurnStarted turn:
                        _origin = null;
                        if (_config.IsHuman(turn.PlayerIndex))
                            ShowBanner(_config.FixedViewer ? "Ваш ход" : $"Ход: {views[0].Players[turn.PlayerIndex].Name}");
                        break;
                    case DamageDealt or Healed or ArmorGained or CharacterBuffed:
                    {
                        // Everything hit at once (an explosion) pops up together.
                        var group = new List<GameEvent>();
                        while (i < events.Count && events[i] is DamageDealt or Healed or ArmorGained or CharacterBuffed
                                   or DivineShieldLost or WeaponDurabilityLost or EffectTriggered)
                            group.Add(events[i++]);
                        i--;
                        ApplyStatsUpTo(i); // health drops together with the numbers
                        await HitStep(group, views);
                        break;
                    }
                    case MinionDied:
                    {
                        var dead = new List<MinionDied>();
                        while (i < events.Count && events[i] is MinionDied or EffectTriggered)
                        {
                            if (events[i] is MinionDied died)
                                dead.Add(died);
                            i++;
                        }

                        i--;
                        await DeathStep(dead);
                        Forget(dead.Select(d => (d.PlayerIndex, d.MinionId)));
                        break;
                    }
                }
            }
        }
        catch (Exception e)
        {
            // An animation must never hold the game up: show the result anyway.
            GD.PrintErr($"Animation failed: {e}");
        }

        if (epoch != _animationEpoch)
            return;

        _animating = false;
        _queueBusy = false;
        _skipping = false;
        Handle(update, log: false);
        Render();
    }

    /// <summary>Waits, faster with the speed setting; nothing when skipping.</summary>
    private async Task Wait(double seconds)
    {
        if (!AnimationsOn || seconds <= 0)
            return;
        await ToSignal(GetTree().CreateTimer(seconds / TimeScale), SceneTreeTimer.SignalName.Timeout);
    }

    private Tween Animate(Node node)
    {
        var tween = node.CreateTween();
        tween.SetSpeedScale(TimeScale);
        return tween;
    }

    #region Steps

    private async Task MagneticPlayStep(MinionMagnetized fusion)
    {
        if (!_characterWidgets.TryGetValue(fusion.TargetMinionId, out var target)) return;
        var definition = Definition(fusion.CardDefinitionId);
        if (definition is null) return;
        var face = CardFace.Create(CardInfo.From(definition), 0.65f);
        var size = CardFace.BaseSize * 0.65f;
        face.Size = size;
        face.PivotOffset = size / 2;
        var destination = target.GetGlobalRect().GetCenter();
        _handWidgets.TryGetValue(fusion.MagneticCardId, out var hand);
        face.Position = (hand?.GetGlobalRect().GetCenter() ?? HeroCenter(fusion.PlayerIndex) ?? destination) - size / 2;
        if (hand is not null) hand.Visible = false;
        _floats.AddChild(face);
        try
        {
            var tween = Animate(face);
            tween.TweenProperty(face, "position", destination - new Vector2(size.X * 1.15f, size.Y / 2), 0.22);
            tween.TweenProperty(face, "position", destination - size / 2, 0.28).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            tween.Parallel().TweenProperty(face, "scale", Vector2.One * 0.15f, 0.28);
            tween.Parallel().TweenProperty(face, "modulate:a", 0.0f, 0.28);
            await Wait(0.5);
            Burst(destination, new Color(1f, 0.65f, 0.12f), 24, 0.8f);
            await Wait(0.12);
        }
        finally { if (IsInstanceValid(face)) face.QueueFree(); }
    }

    private async Task PlayCardStep(CardPlayed played, IReadOnlyList<GameView> views)
    {
        _handWidgets.TryGetValue(played.CardId, out var fromHand);
        var definition = played.CardDefinitionId.Length > 0 && _config.Cards?.TryGet(played.CardDefinitionId, out var card) == true
            ? card
            : null;

        // A minion goes straight to its place when it's summoned (the next event); its
        // Battlecry's target is shot at from there.
        if (definition?.Type == CardType.Minion && played.TargetId is { } battlecryTarget)
            _battlecries[played.CardId] = (battlecryTarget, definition);

        if (played.PlayerIndex == _viewer && fromHand is not null)
        {
            if (definition?.Type == CardType.Minion)
                return;

            // Our own spell (weapon, hero): it flies from the hand to the middle.
            AddCreator(fromHand, fromHand.Size, played.CreatedBy);
            fromHand.ZIndex = 20;
            fromHand.PivotOffset = fromHand.Size / 2;
            var target = new Vector2(CenterX - 300, MiddleY - 40) - fromHand.Size / 2;
            _origin = new Vector2(CenterX - 300, MiddleY - 40);
            var tween = Animate(fromHand);
            tween.TweenProperty(fromHand, "position", target, 0.25).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            tween.Parallel().TweenProperty(fromHand, "scale", Vector2.One * 1.4f, 0.25);
            tween.TweenInterval(0.35);
            tween.TweenProperty(fromHand, "modulate:a", 0.0, 0.15);
            await Wait(0.4);

            if (played.TargetId is { } aimed)
                await Projectile(HeroCenter(played.PlayerIndex) ?? target + fromHand.Size / 2, aimed, definition);
            else
                await Wait(0.2);
            return;
        }

        // The other player's card: shown big on the left for a moment, like in Hearthstone.
        var start = fromHand is not null ? fromHand.GetGlobalRect().Position : new Vector2(CenterX, 0);
        if (fromHand is not null)
            fromHand.Visible = false;
        var shown = ShowBigCard(definition, start, 0.8 + (definition?.Type == CardType.Minion ? 0 : 0.3), played.CreatedBy,
            played.PlayerIndex, played.Text);
        _origin = BigCardCenter;
        await Wait(shown - 0.3);
        if (played.TargetId is { } aimedAt && definition?.Type != CardType.Minion)
            await Projectile(HeroCenter(played.PlayerIndex) ?? BigCardCenter, aimedAt, definition);
        else
            await Wait(0.3);
    }

    #region The board while it plays

    /// <summary>Where the latest effect comes from (a played card, a minion, the Hero Power): cards it gives fly from there.</summary>
    private Vector2? _origin;

    /// <summary>Cards given (not drawn) while the update played, and where they came from.</summary>
    private readonly Dictionary<int, Vector2> _addedFrom = new();

    private Vector2? CenterOf(int id) =>
        _characterWidgets.TryGetValue(id, out var widget) && IsInstanceValid(widget) ? widget.GetGlobalRect().GetCenter() : null;

    /// <summary>Where a player's deck is: cards are drawn from and shuffled into it there.</summary>
    private Vector2 DeckPoint(int player) =>
        new(TableWidth - 95, player == _viewer ? MyHeroY + 10 : OpponentHeroY - 60);

    private CardDefinition? Definition(string id) =>
        id.Length > 0 && _config.Cards?.TryGet(id, out var card) == true ? card : null;

    /// <summary>A card burns: hand full, or destroyed in the deck or hand (Gnomeferatu).</summary>
    private async Task BurnStep(int player, string cardId, Control? fromHand)
    {
        if (!AnimationsOn)
            return;

        const float scale = 0.9f;
        var definition = Definition(cardId);
        Control face = definition is not null ? CardFace.Create(CardInfo.From(definition), scale) : CardFace.Back(scale);
        var size = CardFace.BaseSize * scale;
        face.Size = size;
        face.PivotOffset = size / 2;
        var deck = DeckPoint(player);
        var shownAt = new Vector2(deck.X - 260, player == _viewer ? MyHeroY - 120 : OpponentHeroY + 10) - size / 2;
        face.Position = fromHand is not null ? fromHand.GetGlobalRect().Position : deck - size / 2;
        face.Scale = Vector2.One * 0.5f;
        if (fromHand is not null)
            fromHand.Visible = false;
        _floats.AddChild(face);

        var tween = Animate(face);
        tween.TweenProperty(face, "position", shownAt, 0.25).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.Parallel().TweenProperty(face, "scale", Vector2.One, 0.25);
        tween.TweenInterval(0.35);
        tween.TweenCallback(Callable.From(() => Burst(shownAt + size / 2, new Color(1, 0.55f, 0.15f), 40, 1.1f)));
        tween.TweenProperty(face, "modulate", new Color(1, 0.35f, 0.05f, 0), 0.45);
        tween.Parallel().TweenProperty(face, "scale", Vector2.One * 0.6f, 0.45).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(face.QueueFree));
        await Wait(0.9);
    }

    /// <summary>Discarded cards (Doomguard, Soulfire): they leave the hand face up and burn away in violet.</summary>
    private async Task DiscardStep(List<CardDiscarded> discarded)
    {
        if (!AnimationsOn || discarded.Count == 0)
            return;

        const float scale = 0.9f;
        var size = CardFace.BaseSize * scale;
        for (var n = 0; n < discarded.Count; n++)
        {
            var card = discarded[n];
            var definition = Definition(card.CardDefinitionId);
            Control face = definition is not null ? CardFace.Create(CardInfo.From(definition), scale) : CardFace.Back(scale);
            face.Size = size;
            face.PivotOffset = size / 2;
            var start = _handWidgets.TryGetValue(card.CardId, out var inHand) ? inHand.GetGlobalRect().Position : DeckPoint(card.PlayerIndex) - size / 2;
            if (inHand is not null)
                inHand.Visible = false;
            var mine = card.PlayerIndex == _viewer;
            // On the left, out of the way of the board.
            var shown = new Vector2(120 + n * (size.X + 16), mine ? MiddleY + 30 : MiddleY - 30 - size.Y);
            face.Position = start;
            face.Scale = Vector2.One * 0.6f;
            _floats.AddChild(face);

            var tween = Animate(face);
            tween.TweenProperty(face, "position", shown, 0.28).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            tween.Parallel().TweenProperty(face, "scale", Vector2.One, 0.28);
            tween.TweenInterval(0.45);
            var center = shown + size / 2;
            tween.TweenCallback(Callable.From(() => Burst(center, new Color(0.7f, 0.35f, 1f), 36, 1f)));
            tween.TweenProperty(face, "modulate", new Color(0.6f, 0.2f, 1f, 0), 0.45);
            tween.Parallel().TweenProperty(face, "scale", Vector2.One * 0.6f, 0.45).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            tween.TweenCallback(Callable.From(face.QueueFree));
        }

        await Wait(1.0);
    }

    /// <summary>Buffs to cards in hand: a spark from whatever gives it to each card, which flashes.</summary>
    private async Task HandBuffStep(List<CardBuffedInHand> buffed)
    {
        if (!AnimationsOn || buffed.Count == 0)
            return;

        var from = _origin ?? new Vector2(CenterX, MiddleY);
        var any = false;
        foreach (var buff in buffed)
        {
            if (!_handWidgets.TryGetValue(buff.CardId, out var card) || !card.Visible)
                continue;

            any = true;
            var to = card.GetGlobalRect().GetCenter();
            var orb = Palette.Decor(Vector2.Zero, new Vector2(28, 28), Palette.WithShadow(Palette.Box(Palette.Selected, Colors.White, 2, 14), 12, 0, 0.9f));
            orb.Position = from - orb.Size / 2;
            _floats.AddChild(orb);
            var label = buff.Attack != 0 || buff.Health != 0 ? $"{Signed(buff.Attack)}/{Signed(buff.Health)}" : "";
            var tween = Animate(orb);
            tween.TweenProperty(orb, "position", to - orb.Size / 2, 0.3).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
            tween.TweenCallback(Callable.From(() =>
            {
                orb.QueueFree();
                if (!IsInstanceValid(card))
                    return;
                Flash(card, new Color(1, 0.9f, 0.3f, 0.55f));
                Burst(to, Palette.Selected, 14, 0.6f);
                if (label.Length > 0)
                    Pop(buff.CardId, label, Palette.Selected, card);
            }));
        }

        if (any)
            await Wait(0.75);
    }

    /// <summary>A number over a card in hand.</summary>
    private void Pop(int id, string text, Color color, Control card)
    {
        var label = Palette.MakeLabel(text, 30, color, Palette.Bold, HorizontalAlignment.Center, outline: 7);
        label.Size = new Vector2(200, 46);
        label.Position = card.GetGlobalRect().GetCenter() - label.Size / 2 - new Vector2(0, 40);
        _floats.AddChild(label);
        var tween = Animate(label);
        tween.TweenInterval(0.3);
        tween.TweenProperty(label, "position:y", label.Position.Y - 40, 0.5);
        tween.Parallel().TweenProperty(label, "modulate:a", 0.0, 0.45);
        tween.TweenCallback(Callable.From(label.QueueFree));
        _ = id;
    }

    /// <summary>Cards shuffled into a deck (Jade Idol, Scroll of Wonder): they appear and fly into it.</summary>
    private async Task ShuffleStep(List<CardShuffledIntoDeck> shuffled)
    {
        if (!AnimationsOn || shuffled.Count == 0)
            return;

        const float scale = 0.7f;
        var size = CardFace.BaseSize * scale;
        var from = _origin ?? new Vector2(CenterX, MiddleY);
        for (var n = 0; n < shuffled.Count; n++)
        {
            var card = shuffled[n];
            var definition = Definition(card.CardDefinitionId);
            Control face = definition is not null ? CardFace.Create(CardInfo.From(definition), scale) : CardFace.Back(scale);
            face.Size = size;
            face.PivotOffset = size / 2;
            var spread = (n - (shuffled.Count - 1) / 2f) * (size.X + 12);
            var shown = from + new Vector2(spread, 0) - size / 2;
            face.Position = from - size / 2;
            face.Scale = Vector2.One * 0.3f;
            face.Modulate = new Color(1, 1, 1, 0);
            _floats.AddChild(face);

            var tween = Animate(face);
            tween.TweenProperty(face, "position", shown, 0.2).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            tween.Parallel().TweenProperty(face, "scale", Vector2.One, 0.2);
            tween.Parallel().TweenProperty(face, "modulate:a", 1.0, 0.12);
            tween.TweenInterval(0.35 + n * 0.1);
            tween.TweenProperty(face, "position", DeckPoint(card.PlayerIndex) - size / 2, 0.3).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            tween.Parallel().TweenProperty(face, "scale", Vector2.One * 0.35f, 0.3);
            tween.TweenProperty(face, "modulate:a", 0.0, 0.08);
            tween.TweenCallback(Callable.From(face.QueueFree));
        }

        await Wait(0.9 + shuffled.Count * 0.1);
    }

    /// <summary>The stats changes of the update being played, by event (see <see cref="EventsUpdate.Stats"/>).</summary>
    private IReadOnlyList<BoardStats?> _stats = Array.Empty<BoardStats?>();

    private int _statsApplied = -1;
    private int _eventIndex;

    /// <summary>Shows the stats as they were after the event at <paramref name="index"/> (and all before it).</summary>
    private void ApplyStatsUpTo(int index)
    {
        for (var k = _statsApplied + 1; k <= index && k < _stats.Count; k++)
        {
            if (_stats[k] is not { } changed)
                continue;
            foreach (var stats in changed.Characters)
            {
                if (!_characterWidgets.TryGetValue(stats.Id, out var widget) || !IsInstanceValid(widget))
                    continue;
                switch (widget)
                {
                    case MinionWidget minion:
                        minion.Restat(stats with { Health = Math.Max(0, stats.Health) });
                        break;
                    case HeroWidget hero:
                        if (stats.Armor < hero.Hero.Armor)
                            CrackArmor(hero);
                        hero.Restat(stats);
                        break;
                }
            }

            foreach (var weapon in changed.Weapons)
            {
                if (_weaponWidgets.TryGetValue(weapon.Player, out var shown) && shown.Id == weapon.Id
                    && shown.Widget is WeaponWidget widget && IsInstanceValid(widget))
                    widget.Restat(weapon);
            }

            foreach (var card in changed.Hand)
            {
                if (_handWidgets.TryGetValue(card.Id, out var shown) && shown is HandCardWidget widget && IsInstanceValid(widget))
                    widget.Restat(card);
            }
        }

        _statsApplied = Math.Max(_statsApplied, Math.Min(index, _stats.Count - 1));
    }

    /// <summary>Battlecry targets of minions being played, by minion id.</summary>
    private readonly Dictionary<int, (int Target, CardDefinition Card)> _battlecries = new();

    /// <summary>The minions on each side as the animation goes (summons come in, the dead go out).</summary>
    private readonly Dictionary<int, List<int>> _liveBoard = new();

    private void StartLiveBoard()
    {
        _liveBoard.Clear();
        _battlecries.Clear();
        if (View is not { } view)
            return;
        foreach (var player in view.Players)
            _liveBoard[player.Index] = player.Board.Select(m => m.Id).ToList();
    }

    /// <summary>Where a minion stands on its side's board (the same layout as <see cref="RenderBoard"/>).</summary>
    private Vector2 SlotPosition(int player, int index, int count)
    {
        const float spacing = 146f;
        var width = count * spacing - (spacing - MinionWidget.TokenSize.X);
        var left = CenterX - width / 2;
        var centerY = player == _viewer ? MyBoardY : OpponentBoardY;
        return new Vector2(left + index * spacing, centerY - MinionWidget.TokenSize.Y / 2);
    }

    /// <summary>The side's minions move to their places (making room, closing gaps).</summary>
    private void Relayout(int player, int? except = null)
    {
        if (!_liveBoard.TryGetValue(player, out var ids))
            return;
        for (var i = 0; i < ids.Count; i++)
        {
            var place = SlotPosition(player, i, ids.Count);
            _lastBoard[ids[i]] = place;
            if (ids[i] == except || !_characterWidgets.TryGetValue(ids[i], out var widget) || widget.Position == place)
                continue;
            var tween = Animate(widget);
            tween.TweenProperty(widget, "position", place, 0.25).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }
    }

    /// <summary>A minion arrives in its place right away: from its card (played) or out of nowhere (summoned).</summary>
    private async Task SummonStep(MinionSummoned summoned, IReadOnlyList<GameView> views)
    {
        var player = summoned.PlayerIndex;
        if (!_liveBoard.TryGetValue(player, out var ids) || ids.Contains(summoned.MinionId))
            return;

        var owner = views[_viewer].Players[player];
        var minion = owner.Board.FirstOrDefault(m => m.Id == summoned.MinionId)
                     ?? Imagine(summoned.MinionId, summoned.CardDefinitionId, player);
        if (minion is null)
            return;

        ids.Insert(Math.Clamp(summoned.Position, 0, ids.Count), summoned.MinionId);
        var place = SlotPosition(player, ids.IndexOf(summoned.MinionId), ids.Count);
        Relayout(player, except: summoned.MinionId);

        var widget = MinionWidget.Create(minion, owner);
        widget.Position = place;
        _dynamic.AddChild(widget);
        _characterWidgets[summoned.MinionId] = widget;
        _origin = place + MinionWidget.TokenSize / 2; // its Battlecry gives cards from here
        ApplyStatsUpTo(_eventIndex); // as it is when it arrives (before its Battlecry's buffs)

        if (_handWidgets.TryGetValue(summoned.MinionId, out var card) && card.Visible)
        {
            // Our card flies into the gap and becomes the minion.
            card.ZIndex = 20;
            widget.Visible = false;
            var target = place + MinionWidget.TokenSize / 2 - card.Size / 2;
            var tween = Animate(card);
            tween.TweenProperty(card, "position", target, 0.22).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            tween.TweenCallback(Callable.From(() =>
            {
                card.Visible = false;
                widget.Visible = true;
                Pop(widget, from: 0.85f);
            }));
            await Wait(0.3);
        }
        else
        {
            Pop(widget, from: 0.3f);
            await Wait(0.25);
        }

        if (_battlecries.Remove(summoned.MinionId, out var battlecry))
            await Projectile(widget.GetGlobalRect().GetCenter(), battlecry.Target, battlecry.Card);
    }

    /// <summary>A minion that's gone again by the end of the update: drawn from its card.</summary>
    private MinionView? Imagine(int id, string cardId, int player)
    {
        if (_config.Cards?.TryGet(cardId, out var card) != true || card is null)
            return null;

        return new MinionView
        {
            Id = id,
            Owner = player,
            Card = CardInfo.From(card),
            Attack = card.Attack,
            Health = card.Health,
            MaxHealth = card.Health,
            Frozen = false,
            Immune = false,
            CanAttack = false,
            AttackTargets = Array.Empty<int>(),
            Keywords = card.Keywords,
            Silenced = false,
            Sleeping = true,
            HasDeathrattle = card.Deathrattle.Count > 0,
            HasTrigger = card.Triggers.Count > 0 || card.Auras.Count > 0,
            SpellDamage = 0,
        };
    }

    /// <summary>A minion turns into another one (Hex, Polymorph, Evolve) in its place, with a flash.</summary>
    private async Task TransformStep(MinionTransformed transformed, IReadOnlyList<GameView> views)
    {
        var player = transformed.PlayerIndex;
        if (_liveBoard.TryGetValue(player, out var ids) && ids.IndexOf(transformed.OldMinionId) is var at and >= 0)
            ids[at] = transformed.NewMinionId;
        if (_lastBoard.Remove(transformed.OldMinionId, out var stood))
            _lastBoard[transformed.NewMinionId] = stood;
        if (!_characterWidgets.Remove(transformed.OldMinionId, out var old))
            return;

        var owner = views[_viewer].Players[player];
        var minion = owner.Board.FirstOrDefault(m => m.Id == transformed.NewMinionId)
                     ?? Imagine(transformed.NewMinionId, transformed.CardDefinitionId, player);
        if (minion is null)
        {
            _characterWidgets[transformed.NewMinionId] = old;
            return;
        }

        var widget = MinionWidget.Create(minion, owner);
        widget.Position = old.Position;
        _dynamic.AddChild(widget);
        _characterWidgets[transformed.NewMinionId] = widget;
        Burst(old.GetGlobalRect().GetCenter(), new Color(0.75f, 0.6f, 1f), 22, 0.8f);
        old.QueueFree();
        Flash(widget, new Color(1, 1, 1, 0.7f));
        Pop(widget, from: 0.6f);
        await Wait(0.35);
    }

    /// <summary>The dead leave the board; the others close up.</summary>
    private void Forget(IEnumerable<(int Player, int Minion)> gone)
    {
        var sides = new HashSet<int>();
        foreach (var (player, minion) in gone)
        {
            if (_liveBoard.TryGetValue(player, out var ids) && ids.Remove(minion))
                sides.Add(player);
            _lastBoard.Remove(minion);
        }

        foreach (var side in sides)
            Relayout(side);
    }

    #endregion

    /// <summary>Spells and Hero Powers are cast by the hero: their shots start there.</summary>
    private Vector2? HeroCenter(int player) =>
        View?.Players[player].Hero.Id is { } id && _characterWidgets.TryGetValue(id, out var hero)
            ? hero.GetGlobalRect().GetCenter()
            : null;

    private static Vector2 BigCardCenter => new(230 + CardFace.BaseSize.X * 1.25f / 2, MiddleY - 20);

    /// <summary>A glowing ball from a card or Hero Power to its target, bursting on arrival.</summary>
    private async Task Projectile(Vector2 from, int targetId, CardDefinition? definition)
    {
        if (!_characterWidgets.TryGetValue(targetId, out var target) || !AnimationsOn)
            return;

        var color = definition is null ? Palette.Selected : Palette.ClassColor(definition.Class).Lightened(0.35f);
        if (definition?.Class == CardClass.Neutral)
            color = Palette.Selected;
        var to = target.GetGlobalRect().GetCenter();

        var orb = Palette.Decor(Vector2.Zero, new Vector2(40, 40), Palette.WithShadow(Palette.Box(color, Colors.White, 2, 20), 16, 0, 0.9f));
        ((StyleBoxFlat)orb.GetThemeStylebox("panel")).ShadowColor = color with { A = 0.8f };
        orb.Position = from - orb.Size / 2;
        _floats.AddChild(orb);

        var tween = Animate(orb);
        tween.TweenProperty(orb, "position", to - orb.Size / 2, 0.28).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(() =>
        {
            Burst(to, color);
            orb.QueueFree();
        }));
        await Wait(0.3);
    }

    /// <summary>Sparks flying out of a point.</summary>
    private void Burst(Vector2 at, Color color, int amount = 26, float speed = 1)
    {
        var sparks = new CpuParticles2D
        {
            Position = at,
            Emitting = false,
            OneShot = true,
            Amount = amount,
            Lifetime = 0.6,
            Explosiveness = 1,
            Direction = Vector2.Up,
            Spread = 180,
            Gravity = new Vector2(0, 380),
            InitialVelocityMin = 110 * speed,
            InitialVelocityMax = 300 * speed,
            ScaleAmountMin = 3,
            ScaleAmountMax = 7,
            Color = color,
            SpeedScale = TimeScale,
        };
        _floats.AddChild(sparks);
        sparks.Emitting = true;
        var timer = GetTree().CreateTimer(1.2);
        timer.Timeout += () =>
        {
            if (IsInstanceValid(sparks))
                sparks.QueueFree();
        };
    }

    /// <summary>The whole table shakes (a big hit).</summary>
    private void ShakeTable(float strength)
    {
        var tween = Animate(_table);
        for (var i = 0; i < 6; i++)
        {
            var fade = 1 - i / 6f;
            tween.TweenProperty(_table, "position",
                new Vector2((i % 2 == 0 ? 1 : -1) * strength * fade, (i % 3 == 0 ? 1 : -1) * strength * 0.6f * fade), 0.035);
        }

        tween.TweenProperty(_table, "position", Vector2.Zero, 0.04);
    }

    /// <summary>A card shown big on the left side (played by the other player, cast by an effect, a Secret).</summary>
    /// <returns>How long to wait before going on.</returns>
    /// <param name="owner">Whose card it is: fills in its Jade Golem size.</param>
    /// <param name="text">The card's own text when it isn't the printed one (a Kazakus Potion).</param>
    private double ShowBigCard(CardDefinition? definition, Vector2 from, double hold, string? createdBy = null,
        int? owner = null, string? text = null)
    {
        const float scale = 1.25f;
        HideBigCard();
        var ownerView = owner is { } index && View is { } view ? view.Players[index] : null;
        Control face = definition is not null
            ? CardFace.Create(text is null ? CardInfo.From(definition) : CardInfo.From(definition) with { Text = text }, scale, owner: ownerView)
            : CardFace.Back(scale);
        var size = CardFace.BaseSize * scale;
        face.Size = size;
        AddCreator(face, size, createdBy);
        face.PivotOffset = size / 2;
        face.Position = from;
        face.Scale = Vector2.One * 0.4f;
        face.Modulate = new Color(1, 1, 1, 0);
        _floats.AddChild(face);

        var target = new Vector2(230, MiddleY - size.Y / 2 - 20);
        var tween = Animate(face);
        tween.TweenProperty(face, "position", target, 0.25).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.Parallel().TweenProperty(face, "scale", Vector2.One, 0.25);
        tween.Parallel().TweenProperty(face, "modulate:a", 1.0, 0.15);
        tween.TweenInterval(hold + 0.4);
        tween.TweenProperty(face, "modulate:a", 0.0, 0.25);
        tween.TweenCallback(Callable.From(face.QueueFree));
        _bigCard = face;
        return 0.25 + hold;
    }

    /// <summary>The card shown big is gone once something else happens.</summary>
    private void HideBigCard()
    {
        if (_bigCard is null || !IsInstanceValid(_bigCard))
            return;

        var old = _bigCard;
        _bigCard = null;
        var tween = old.CreateTween();
        tween.TweenProperty(old, "modulate:a", 0.0, 0.12);
        tween.TweenCallback(Callable.From(old.QueueFree));
    }

    /// <summary>"Создано: …" under a card being played or revealed that didn't come from the deck.</summary>
    private void AddCreator(Control card, Vector2 size, string? createdBy)
    {
        if (Definition(createdBy ?? "") is not { } maker)
            return;
        var box = Palette.Decor(new Vector2(8, size.Y + 6), new Vector2(size.X - 16, 34),
            Palette.Box(new Color(0.1f, 0.09f, 0.08f, 0.95f), new Color("8a7a5c"), 2, 8));
        box.AddChild(Palette.Placed($"Создано: {maker.Name}", 15, Vector2.Zero, box.Size, Palette.Text, Palette.Condensed, 2));
        card.AddChild(box);
    }

    private async Task ShowCardStep(string definitionId, double hold, string? createdBy = null, int? owner = null)
    {
        var definition = definitionId.Length > 0 && _config.Cards?.TryGet(definitionId, out var card) == true ? card : null;
        await Wait(ShowBigCard(definition, new Vector2(CenterX, MiddleY), hold, createdBy, owner));
    }

    private async Task AttackStep(AttackDeclared attack)
    {
        if (!_characterWidgets.TryGetValue(attack.AttackerId, out var attacker)
            || !_characterWidgets.TryGetValue(attack.DefenderId, out var defender))
            return;

        // A lunge: a short wind-up, a hit next to the target, and back.
        attacker.ZIndex = 20;
        var start = attacker.Position;
        var toward = defender.Position + defender.Size / 2 - (attacker.Position + attacker.Size / 2);
        var direction = toward.Normalized();
        var hit = start + toward - direction * (defender.Size.Y * 0.55f);

        var tween = Animate(attacker);
        tween.TweenProperty(attacker, "position", start - direction * 18, 0.1).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(attacker, "position", hit, 0.16).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        var heavy = attacker is MinionWidget { Minion.Attack: >= 7 } || attacker is HeroWidget { Hero.Attack: >= 7 };
        tween.TweenCallback(Callable.From(() =>
        {
            Shake(defender, 7);
            Burst(defender.GetGlobalRect().GetCenter(), new Color(1, 0.85f, 0.6f), heavy ? 30 : 14, heavy ? 1.3f : 0.8f);
            if (heavy)
                ShakeTable(12);
        }));
        tween.TweenProperty(attacker, "position", start, 0.22).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        await Wait(0.26);
    }

    private async Task HeroPowerStep(HeroPowerUsed power)
    {
        if (!_powerWidgets.TryGetValue(power.PlayerIndex, out var widget))
            return;

        widget.PivotOffset = widget.Size / 2;
        var tween = Animate(widget);
        tween.TweenProperty(widget, "scale", Vector2.One * 1.25f, 0.12).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(widget, "scale", Vector2.One, 0.15);
        await Wait(0.25);
        if (power.TargetId is { } target)
        {
            var definition = _config.Cards?.TryGet(power.CardDefinitionId, out var card) == true ? card : null;
            await Projectile(widget.GetGlobalRect().GetCenter(), target, definition);
        }
    }

    /// <summary>Damage, healing, armor and buffs that happened together: numbers, shakes and flashes.</summary>
    private async Task HitStep(List<GameEvent> group, IReadOnlyList<GameView> views)
    {
        var perTarget = new Dictionary<int, int>();
        var any = false;
        var biggest = 0;
        foreach (var e in group)
        {
            switch (e)
            {
                case DamageDealt d:
                    any |= Pop(d.TargetId, $"−{d.Amount}", Palette.Damaged, perTarget);
                    biggest = Math.Max(biggest, d.Amount);
                    if (_characterWidgets.TryGetValue(d.TargetId, out var hurt))
                    {
                        Shake(hurt, Math.Min(4 + d.Amount * 1.5f, 16));
                        Flash(hurt, new Color(1, 0.15f, 0.1f, 0.55f));
                    }

                    break;
                case Healed h:
                    any |= Pop(h.TargetId, $"+{h.Amount}", Palette.Buffed, perTarget);
                    if (_characterWidgets.TryGetValue(h.TargetId, out var healed))
                        Flash(healed, new Color(0.4f, 1, 0.4f, 0.45f));
                    break;
                case ArmorGained a:
                    any |= Pop(views[0].Players[a.PlayerIndex].Hero.Id, $"+{a.Amount} броня", Palette.ArmorColor, perTarget);
                    break;
                case CharacterBuffed b when b.Attack != 0 || b.Health != 0:
                    any |= Pop(b.CharacterId, $"{Signed(b.Attack)}/{Signed(b.Health)}", Palette.Selected, perTarget);
                    if (_characterWidgets.TryGetValue(b.CharacterId, out var buffed))
                        Flash(buffed, new Color(1, 0.9f, 0.3f, 0.4f));
                    break;
                case DivineShieldLost lost when _characterWidgets.TryGetValue(lost.MinionId, out var shielded):
                    PopShield(shielded);
                    break;
            }
        }

        if (biggest >= 6)
            ShakeTable(Math.Min(4 + biggest, 14));
        if (any)
            await Wait(0.45 + StepPause);
    }

    private async Task DeathStep(List<MinionDied> dead)
    {
        var any = false;
        foreach (var died in dead)
        {
            if (!_characterWidgets.TryGetValue(died.MinionId, out var widget))
                continue;

            any = true;
            Burst(widget.GetGlobalRect().GetCenter(), new Color(0.6f, 0.55f, 0.5f, 0.8f), 18, 0.6f);
            widget.PivotOffset = widget.Size / 2;
            var tween = Animate(widget);
            tween.TweenProperty(widget, "modulate", new Color(0.5f, 0.5f, 0.5f, 0), 0.4).SetDelay(0.05);
            tween.Parallel().TweenProperty(widget, "scale", Vector2.One * 0.75f, 0.4).SetDelay(0.05);
        }

        if (any)
            await Wait(0.45);
    }

    /// <summary>A number floating up from a character.</summary>
    private bool Pop(int id, string text, Color color, Dictionary<int, int> perTarget)
    {
        if (!_characterWidgets.TryGetValue(id, out var widget) || !widget.IsInsideTree())
            return false;

        var index = perTarget.GetValueOrDefault(id);
        perTarget[id] = index + 1;
        var label = Palette.MakeLabel(text, 38, color, Palette.Bold, HorizontalAlignment.Center, outline: 8);
        label.Size = new Vector2(240, 54);
        label.PivotOffset = label.Size / 2;
        label.Position = widget.GetGlobalRect().GetCenter() - label.Size / 2 + new Vector2(0, -6 + index * 36);
        label.Scale = Vector2.One * 0.5f;
        _floats.AddChild(label);

        var tween = Animate(label);
        tween.TweenProperty(label, "scale", Vector2.One, 0.14).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tween.TweenInterval(0.35);
        tween.TweenProperty(label, "position:y", label.Position.Y - 50, 0.6);
        tween.Parallel().TweenProperty(label, "modulate:a", 0.0, 0.5).SetDelay(0.1);
        tween.TweenCallback(Callable.From(label.QueueFree));
        return true;
    }

    private void Shake(Control widget, float strength)
    {
        if (!IsInstanceValid(widget))
            return;

        var origin = widget.Position;
        var tween = Animate(widget);
        for (var i = 0; i < 4; i++)
        {
            var offset = new Vector2((i % 2 == 0 ? 1 : -1) * strength, (i % 3 == 0 ? -1 : 1) * strength * 0.4f);
            tween.TweenProperty(widget, "position", origin + offset * (1 - i * 0.22f), 0.04);
        }

        tween.TweenProperty(widget, "position", origin, 0.05);
    }

    private void Flash(Control widget, Color color)
    {
        if (!IsInstanceValid(widget))
            return;

        var flash = Palette.Decor(Vector2.Zero, widget.Size, Palette.Box(color, radius: 40));
        widget.AddChild(flash);
        var tween = Animate(flash);
        tween.TweenProperty(flash, "modulate:a", 0.0, 0.45).SetDelay(0.05);
        tween.TweenCallback(Callable.From(flash.QueueFree));
    }

    #endregion

    #region Keywords and endings

    /// <summary>Heroes that blew up at the end of the game: they stay gone.</summary>
    private readonly HashSet<int> _exploded = new();

    /// <summary>The Divine Shield bubble bursts.</summary>
    private void PopShield(Control minion)
    {
        if (!AnimationsOn || !IsInstanceValid(minion))
            return;
        var rect = minion.GetGlobalRect();
        var bubble = Palette.Decor(rect.Position - new Vector2(8, 8), rect.Size + new Vector2(16, 16),
            Palette.Box(new Color(1f, 0.88f, 0.4f, 0.35f), new Color(1f, 0.92f, 0.5f), 4, 70));
        bubble.PivotOffset = bubble.Size / 2;
        _floats.AddChild(bubble);
        var tween = Animate(bubble);
        tween.TweenProperty(bubble, "scale", Vector2.One * 1.35f, 0.25).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.Parallel().TweenProperty(bubble, "modulate:a", 0.0, 0.25);
        tween.TweenCallback(Callable.From(bubble.QueueFree));
        Burst(rect.GetCenter(), new Color(1f, 0.88f, 0.4f), 30, 1.1f);
    }

    /// <summary>Ice grows over a character.</summary>
    private async Task FreezeStep(int id)
    {
        if (!AnimationsOn || !_characterWidgets.TryGetValue(id, out var widget) || !IsInstanceValid(widget))
            return;
        var rect = widget.GetGlobalRect();
        var ice = Palette.Decor(rect.Position, rect.Size, Palette.Box(new Color(0.7f, 0.9f, 1f, 0.75f), Colors.White, 3, 50));
        ice.PivotOffset = ice.Size / 2;
        ice.Scale = Vector2.One * 0.2f;
        _floats.AddChild(ice);
        var tween = Animate(ice);
        tween.TweenProperty(ice, "scale", Vector2.One, 0.3).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ice, "modulate:a", 0.0, 0.3);
        tween.TweenCallback(Callable.From(ice.QueueFree));
        Burst(rect.GetCenter(), new Color(0.75f, 0.92f, 1f), 24, 0.6f);
        await Wait(0.35);
    }

    /// <summary>The ice cracks and falls off in shards.</summary>
    private void ThawStep(int id)
    {
        if (!AnimationsOn || !_characterWidgets.TryGetValue(id, out var widget) || !IsInstanceValid(widget))
            return;
        var rect = widget.GetGlobalRect();
        var ice = Palette.Decor(rect.Position, rect.Size, Palette.Box(new Color(0.7f, 0.9f, 1f, 0.5f), Palette.Frozen, 3, 50));
        _floats.AddChild(ice);
        Shake(ice, 4);
        var tween = Animate(ice);
        tween.TweenInterval(0.2);
        tween.TweenCallback(Callable.From(() => Burst(rect.GetCenter(), new Color(0.8f, 0.95f, 1f), 30, 1f)));
        tween.TweenProperty(ice, "modulate:a", 0.0, 0.25);
        tween.TweenCallback(Callable.From(ice.QueueFree));
    }

    /// <summary>A wave goes out from the minion and its text goes grey.</summary>
    private async Task SilenceStep(int id)
    {
        if (!AnimationsOn || !_characterWidgets.TryGetValue(id, out var widget) || !IsInstanceValid(widget))
            return;
        var center = widget.GetGlobalRect().GetCenter();
        var ring = Palette.Box(new Color(0, 0, 0, 0), new Color(0.85f, 0.85f, 1f, 0.9f), 6, 200);
        ring.DrawCenter = false;
        var wave = Palette.Decor(center - new Vector2(100, 100), new Vector2(200, 200), ring);
        wave.PivotOffset = wave.Size / 2;
        wave.Scale = Vector2.One * 0.2f;
        _floats.AddChild(wave);
        var tween = Animate(wave);
        tween.TweenProperty(wave, "scale", Vector2.One * 1.6f, 0.4).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.Parallel().TweenProperty(wave, "modulate:a", 0.0, 0.4);
        tween.TweenCallback(Callable.From(wave.QueueFree));
        var grey = widget.CreateTween();
        grey.TweenProperty(widget, "modulate", new Color(0.55f, 0.55f, 0.6f), 0.15);
        grey.TweenProperty(widget, "modulate", Colors.White, 0.35);
        await Wait(0.4);
    }

    /// <summary>The minion fades into the shadows (Stealth).</summary>
    private async Task FadeIntoStealth(Control widget)
    {
        if (!AnimationsOn || !IsInstanceValid(widget))
            return;
        var tween = Animate(widget);
        tween.TweenProperty(widget, "modulate", new Color(0.6f, 0.6f, 0.8f, 0.4f), 0.25);
        tween.TweenProperty(widget, "modulate", Colors.White, 0.25);
        await Wait(0.3);
    }

    /// <summary>The armor shield cracks when damage gets through it.</summary>
    private void CrackArmor(HeroWidget hero)
    {
        if (!AnimationsOn || !IsInstanceValid(hero))
            return;
        var rect = hero.GetGlobalRect();
        var at = rect.Position + new Vector2(rect.Size.X - 20, rect.Size.Y - 70);
        Burst(at, new Color(0.75f, 0.78f, 0.82f), 26, 0.9f);
        var crack = Palette.Placed("✕", 40, at - new Vector2(30, 30), new Vector2(60, 60), new Color(0.95f, 0.95f, 1f), Palette.Bold, 5);
        _floats.AddChild(crack);
        var tween = Animate(crack);
        tween.TweenInterval(0.15);
        tween.TweenProperty(crack, "modulate:a", 0.0, 0.3);
        tween.TweenCallback(Callable.From(crack.QueueFree));
    }

    /// <summary>An empty deck: a ghost card says so, then the hero takes the damage (the next event).</summary>
    private async Task FatigueStep(FatigueDamage fatigue)
    {
        if (!AnimationsOn)
            return;
        var size = CardFace.BaseSize * 0.9f;
        var card = Palette.Decor(Vector2.Zero, size, Palette.WithShadow(Palette.Box(new Color(0.15f, 0.12f, 0.18f, 0.92f), new Color("8a7aa8"), 3, 14)));
        card.AddChild(Palette.Placed("Колода пуста", 22, new Vector2(0, 60), new Vector2(size.X, 40), Palette.Text, Palette.Bold, 4));
        card.AddChild(Palette.Placed($"Усталость: −{fatigue.Amount}", 20, new Vector2(0, 120), new Vector2(size.X, 36), Palette.Damaged, Palette.Bold, 4));
        var deck = DeckPoint(fatigue.PlayerIndex) - size / 2;
        var shown = new Vector2(deck.X - 280, deck.Y + (fatigue.PlayerIndex == _viewer ? -120 : 60));
        card.Position = deck;
        card.PivotOffset = size / 2;
        card.Scale = Vector2.One * 0.4f;
        card.Modulate = new Color(1, 1, 1, 0);
        _floats.AddChild(card);
        var tween = Animate(card);
        tween.TweenProperty(card, "position", shown, 0.3).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.Parallel().TweenProperty(card, "scale", Vector2.One, 0.3);
        tween.Parallel().TweenProperty(card, "modulate:a", 0.85, 0.2);
        tween.TweenInterval(0.6);
        tween.TweenProperty(card, "modulate:a", 0.0, 0.3);
        tween.TweenCallback(Callable.From(card.QueueFree));
        await Wait(0.8);
    }

    /// <summary>The loser's portrait cracks, shakes and blows up, like in Hearthstone.</summary>
    private async Task GameOverStep(GameOver over, IReadOnlyList<GameView> views)
    {
        var losers = views[0].Players.Where(p => over.WinnerIndex != p.Index).Select(p => p.Hero.Id).ToList();
        foreach (var id in losers)
            _exploded.Add(id);
        if (!AnimationsOn)
            return;

        var widgets = losers.Where(_characterWidgets.ContainsKey).Select(id => _characterWidgets[id]).Where(IsInstanceValid).ToList();
        foreach (var hero in widgets)
        {
            // Cracks across the portrait.
            foreach (var (from, to) in new[] { (new Vector2(30, 20), new Vector2(110, 140)), (new Vector2(130, 30), new Vector2(50, 120)), (new Vector2(80, 10), new Vector2(90, 150)) })
            {
                var line = new Line2D { Points = new[] { from, (from + to) / 2 + new Vector2(12, -8), to }, Width = 4, DefaultColor = new Color(1, 0.95f, 0.8f) };
                hero.AddChild(line);
            }

            Shake(hero, 8);
        }

        await Wait(0.6);
        foreach (var hero in widgets)
        {
            hero.PivotOffset = hero.Size / 2;
            Burst(hero.GetGlobalRect().GetCenter(), new Color(1f, 0.6f, 0.25f), 70, 2.2f);
            Burst(hero.GetGlobalRect().GetCenter(), new Color(0.45f, 0.4f, 0.35f), 50, 1.6f);
            var tween = Animate(hero);
            tween.TweenProperty(hero, "scale", Vector2.One * 1.4f, 0.12);
            tween.TweenProperty(hero, "scale", Vector2.One * 0.2f, 0.25);
            tween.Parallel().TweenProperty(hero, "modulate:a", 0.0, 0.25);
        }

        if (widgets.Count > 0)
            ShakeTable(16);
        await Wait(1.0);
    }

    #endregion

    #region Mana and weapons

    /// <summary>Weapons on the table, by player: the weapon's id and its widget.</summary>
    private readonly Dictionary<int, (int Id, Widget Widget)> _weaponWidgets = new();

    /// <summary>The ten mana crystals of each player, as drawn.</summary>
    private readonly Dictionary<int, List<Panel>> _crystalPanels = new();

    private readonly Dictionary<int, (int Mana, int Max, int Locked, int Overload)> _lastMana = new();
    private readonly Dictionary<int, int?> _lastWeapon = new();

    /// <summary>
    /// After drawing: crystals that filled light up one by one (the start of a turn), spent ones
    /// flash out, newly locked ones (Overload) flash red; a new weapon slams down.
    /// </summary>
    private void AnimateManaAndWeapons()
    {
        if (View is not { } view)
            return;

        foreach (var player in view.Players)
        {
            var now = (player.Mana, player.MaxMana, player.LockedMana, player.Overload);
            var known = _lastMana.TryGetValue(player.Index, out var before);
            _lastMana[player.Index] = now;
            var weaponNow = _weaponWidgets.TryGetValue(player.Index, out var weapon) ? weapon.Id : (int?)null;
            var weaponKnown = _lastWeapon.TryGetValue(player.Index, out var weaponBefore);
            _lastWeapon[player.Index] = weaponNow;

            if (Speed == AnimationSpeed.Off || _skipping)
                continue;

            if (known && _crystalPanels.TryGetValue(player.Index, out var crystals))
                AnimateCrystals(crystals, before, now);

            if (weaponKnown && weaponNow is not null && weaponNow != weaponBefore)
                SlamWeapon(weapon.Widget);
        }
    }

    private void AnimateCrystals(List<Panel> crystals, (int Mana, int Max, int Locked, int Overload) before,
        (int Mana, int Max, int Locked, int Overload) now)
    {
        var lit = 0;
        for (var i = 0; i < crystals.Count; i++)
        {
            var crystal = crystals[i];
            var wasFull = i < before.Mana;
            var isFull = i < now.Mana;
            var wasLocked = i >= before.Max - before.Locked && i < before.Max;
            var isLocked = i >= now.Max - now.Locked && i < now.Max;

            if (isFull && !wasFull || i >= before.Max && i < now.Max)
            {
                // Lights up: a pop and a flash, one crystal after the other.
                crystal.Scale = Vector2.One * 0.3f;
                crystal.Modulate = new Color(2.2f, 2.2f, 2.6f);
                var tween = Animate(crystal);
                tween.TweenInterval(lit++ * 0.06);
                tween.TweenProperty(crystal, "scale", Vector2.One, 0.25).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                tween.Parallel().TweenProperty(crystal, "modulate", Colors.White, 0.4);
            }
            else if (wasFull && !isFull && !isLocked)
            {
                // Spent: the blue drains away.
                var spent = Palette.Decor(Vector2.Zero, new Vector2(20, 20), Palette.Box(Palette.Mana.Lightened(0.3f), Colors.White, 1, 5));
                crystal.AddChild(spent);
                var tween = Animate(spent);
                tween.TweenProperty(spent, "modulate:a", 0.0, 0.45).SetDelay(0.05);
                tween.TweenCallback(Callable.From(spent.QueueFree));
            }

            if (isLocked && !wasLocked)
            {
                crystal.Modulate = new Color(2.5f, 0.8f, 0.6f);
                var tween = Animate(crystal);
                tween.TweenProperty(crystal, "modulate", Colors.White, 0.6);
                Shake(crystal, 3);
            }
        }

        if (now.Overload > before.Overload && crystals.Count > 0 && crystals[0].IsInsideTree())
        {
            var label = Palette.MakeLabel($"Перегрузка +{now.Overload - before.Overload}", 22, new Color("ff9a8a"), Palette.Bold, outline: 5);
            label.Size = new Vector2(260, 34);
            label.Position = crystals[0].GetGlobalRect().Position + new Vector2(0, -36);
            _floats.AddChild(label);
            var tween = Animate(label);
            tween.TweenInterval(0.6);
            tween.TweenProperty(label, "position:y", label.Position.Y - 24, 0.6);
            tween.Parallel().TweenProperty(label, "modulate:a", 0.0, 0.6);
            tween.TweenCallback(Callable.From(label.QueueFree));
        }
    }

    /// <summary>A new weapon comes down on the table.</summary>
    private void SlamWeapon(Widget weapon)
    {
        weapon.PivotOffset = weapon.Size / 2;
        weapon.Scale = Vector2.One * 1.8f;
        weapon.Modulate = new Color(1, 1, 1, 0);
        var tween = Animate(weapon);
        tween.TweenProperty(weapon, "scale", Vector2.One, 0.22).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.Parallel().TweenProperty(weapon, "modulate:a", 1.0, 0.12);
        tween.TweenCallback(Callable.From(() =>
        {
            if (!IsInstanceValid(weapon))
                return;
            Burst(weapon.GetGlobalRect().GetCenter(), new Color(0.85f, 0.85f, 0.9f), 20, 0.8f);
            ShakeTable(5);
        }));
    }

    /// <summary>A weapon breaks: it cracks, tilts and falls apart.</summary>
    private async Task BreakWeaponStep(WeaponDestroyed destroyed)
    {
        if (!_weaponWidgets.TryGetValue(destroyed.PlayerIndex, out var weapon) || weapon.Id != destroyed.WeaponId
            || !IsInstanceValid(weapon.Widget) || !AnimationsOn)
            return;

        var widget = weapon.Widget;
        widget.PivotOffset = widget.Size / 2;
        Flash(widget, new Color(1, 1, 1, 0.6f));
        Shake(widget, 6);
        var tween = Animate(widget);
        tween.TweenInterval(0.2);
        tween.TweenCallback(Callable.From(() => Burst(widget.GetGlobalRect().GetCenter(), new Color(0.6f, 0.6f, 0.65f), 30, 1f)));
        tween.TweenProperty(widget, "rotation", 0.5f, 0.35).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.Parallel().TweenProperty(widget, "scale", Vector2.One * 0.6f, 0.35);
        tween.Parallel().TweenProperty(widget, "modulate", new Color(0.5f, 0.5f, 0.5f, 0), 0.35);
        await Wait(0.55);
    }

    #endregion

    #region Sliding into place

    /// <summary>
    /// After drawing: what moved slides from where it was, new minions pop in (or come from the
    /// card that was played), new cards in hand come from the deck.
    /// </summary>
    private void AnimateLayout()
    {
        AnimateManaAndWeapons();
        var board = _characterWidgets.ToDictionary(w => w.Key, w => w.Value.Position);
        var hand = _handWidgets.ToDictionary(w => w.Key, w => w.Value.Position);
        var viewerChanged = _viewer != _lastViewer;
        var (lastBoard, lastHand) = (_lastBoard, _lastHand);
        (_lastBoard, _lastHand, _lastViewer) = (board, hand, _viewer);

        if (Speed == AnimationSpeed.Off || viewerChanged || lastBoard.Count == 0)
        {
            _addedFrom.Clear();
            return;
        }

        foreach (var (id, widget) in _characterWidgets)
        {
            var target = widget.Position;
            if (lastBoard.TryGetValue(id, out var was))
            {
                if (was != target)
                    Slide(widget, was, target, 0.25);
            }
            else if (lastHand.TryGetValue(id, out var flown))
            {
                // Played from hand without animation: the minion lands where its card was.
                Slide(widget, flown, target, 0.22);
                Pop(widget, from: 0.85f);
            }
            else
            {
                Pop(widget, from: 0.3f);
            }
        }

        var newCards = 0;
        foreach (var (id, widget) in _handWidgets)
        {
            var target = widget.Position;
            if (lastHand.TryGetValue(id, out var was))
            {
                if (was != target)
                    Slide(widget, was, target, 0.22);
                continue;
            }

            // A new card: from the deck, on the right, one after the other; a given one
            // (Discover, "add to your hand") from the card or minion that gave it.
            var mine = target.Y > MiddleY;
            var deck = _addedFrom.Remove(id, out var givenBy)
                ? givenBy - widget.Size / 2
                : DeckPoint(mine ? _viewer : 1 - _viewer) - widget.Size / 2;
            widget.Modulate = new Color(1, 1, 1, 0);
            var tween = Animate(widget);
            tween.TweenInterval(newCards++ * 0.12);
            tween.TweenCallback(Callable.From(() => widget.Position = deck));
            tween.TweenProperty(widget, "modulate:a", 1.0, 0.1);
            tween.Parallel().TweenProperty(widget, "position", target, 0.35).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }

        _addedFrom.Clear();
    }

    private void Slide(Control widget, Vector2 from, Vector2 to, double seconds)
    {
        widget.Position = from;
        var tween = Animate(widget);
        tween.TweenProperty(widget, "position", to, seconds).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
    }

    private void Pop(Control widget, float from)
    {
        widget.PivotOffset = widget.Size / 2;
        widget.Scale = Vector2.One * from;
        widget.Modulate = new Color(1, 1, 1, 0.2f);
        var tween = Animate(widget);
        tween.TweenProperty(widget, "scale", Vector2.One, 0.25).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tween.Parallel().TweenProperty(widget, "modulate:a", 1.0, 0.15);
    }

    #endregion
}
