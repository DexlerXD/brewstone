using BrewStone.Client.Ui;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;
using Godot;

namespace BrewStone.Client.Match;

public partial class MatchScreen
{
    private async Task StartingPowerStep(StartingHeroPowerChanged change, IReadOnlyList<GameView> views)
    {
        // Reconnect/refresh snapshots never contain this event, so the reveal is not replayed.
        await ShowCardStep(change.SourceCardId, 1.15, owner: change.PlayerIndex);
        if (!_powerWidgets.TryGetValue(change.PlayerIndex, out var old)) return;
        var position = old.Position;
        var color = change.BeforePowerId == change.AfterPowerId ? new Color("66d9a3") : new Color("dab86b");
        var center = old.GetGlobalRect().GetCenter();
        Burst(center, color, 28, 1.0f);
        old.PivotOffset = old.Size / 2;
        var shrink = Animate(old);
        shrink.TweenProperty(old, "scale", Vector2.Zero, 0.24);
        await Wait(0.26);
        old.Visible = false;
        var player = views[0].Players[change.PlayerIndex];
        var info = _config.Cards?.TryGet(change.AfterPowerId, out var definition) == true
            ? CardInfo.From(definition) : player.HeroPower.Card;
        var power = player.HeroPower with { Card = info, Cost = change.AfterCost, Usable = false };
        var replacement = HeroPowerWidget.Create(power, player);
        replacement.Position = position;
        replacement.PivotOffset = replacement.Size / 2;
        replacement.Scale = Vector2.Zero;
        AddWidget(replacement);
        _powerWidgets[change.PlayerIndex] = replacement;
        var pop = Animate(replacement);
        pop.TweenProperty(replacement, "scale", Vector2.One * 1.2f, 0.3).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        pop.TweenProperty(replacement, "scale", Vector2.One, 0.2);
        Flash(replacement, color);
        await Wait(0.7);
    }
}
