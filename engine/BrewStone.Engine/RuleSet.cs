namespace BrewStone.Engine;

/// <summary>
/// The Hearthstone rules a game is played by, worked out from the format's patch. Rules that
/// changed between patches are properties here, so the engine asks the rule set instead of
/// assuming a year. The list of such changes is in the rules summary ("Rules that depend on the
/// date", V1–V11).
/// </summary>
/// <remarks>
/// The engine models the rules of patches from <see cref="Earliest"/> up to (not including)
/// <see cref="ModelledBefore"/>. A format outside that range gives an error that names the rule
/// changes still missing, instead of being played by the wrong rules.
/// </remarks>
public sealed record RuleSet
{
    /// <summary>Patch 10.0 (Kobolds &amp; Catacombs, build 22611, 2017-12-07).</summary>
    public static readonly Version Earliest = new(10, 0, 0, 22611);

    /// <summary>Patch 11.2 (2018-06-05), the first patch with a rule change the engine doesn't model.</summary>
    public static readonly Version ModelledBefore = new(11, 2);

    /// <summary>Rule changes in earlier patches that the engine doesn't model (it plays by the newer rules).</summary>
    private const string EarlierChanges =
        "9.2: \"after\" triggers need to be in play when the action starts, Counterspell doesn't stop the rest of "
        + "the sequence, the second player's triggers are queued with the first's (V4, V10); 9.0: weapons can be "
        + "pending destroy, Murloc Tidecaller in the Summon Resolution Step (V7, V8); 10.0: an aura update and a "
        + "Summon Resolution Step after a Forced Death Phase (V9)";

    /// <summary>Rule changes in later patches that the engine doesn't model yet.</summary>
    private const string LaterChanges =
        "11.2: \"whenever\" and \"after you cast\" triggers ignore a countered spell, Deathrattles during Defile "
        + "(V1, V6); 12.2: Casts When Drawn becomes a keyword that draws the next card (V12); 16.6: Yogg-Saron keeps "
        + "casting after it's gone (V2); 22.0: enchantment priority categories (V11)";

    private RuleSet(Version patch) => Patch = patch;

    /// <summary>The patch the rules are from.</summary>
    public Version Patch { get; }

    /// <summary>The rules of <see cref="Earliest"/>: for games without a format (tests, "any card").</summary>
    public static RuleSet Default { get; } = new(Earliest);

    /// <exception cref="NotSupportedException">The engine doesn't model the rules of this patch.</exception>
    public static RuleSet For(Version patch)
    {
        if (patch < Earliest)
            throw new NotSupportedException(
                $"The rules of patch {patch} aren't modelled: the engine plays by patch {Earliest} and later. "
                + $"Missing: {EarlierChanges}.");
        if (patch >= ModelledBefore)
            throw new NotSupportedException(
                $"The rules of patch {patch} aren't modelled yet: the engine plays by patches before {ModelledBefore}. "
                + $"Missing: {LaterChanges}.");
        return new RuleSet(patch);
    }

    /// <summary>"1.2.3.4" or "1.2" as a patch version.</summary>
    /// <exception cref="FormatException">Not a version.</exception>
    public static Version ParsePatch(string text) =>
        Version.TryParse(text, out var version)
            ? version
            : throw new FormatException($"'{text}' is not a patch version like \"10.0.0.22611\".");

    /// <summary>
    /// V1: "after you cast a spell" triggers still resolve for a countered spell (until patch 11.2).
    /// </summary>
    public bool AfterSpellTriggersOnCounteredSpell => Patch < new Version(11, 2);

    /// <summary>
    /// V2: Yogg-Saron, Hope's End stops casting once it's destroyed, silenced, transformed or
    /// returned to hand (patch 6.1.3 to 16.6).
    /// </summary>
    public bool YoggStopsWhenGone => Patch >= new Version(6, 1, 3) && Patch < new Version(16, 6);
}
