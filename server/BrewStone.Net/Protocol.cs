using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Hosting;

namespace BrewStone.Net;

/// <summary>
/// Everything that goes over the wire. A connection is a TCP stream of messages, each one
/// JSON (see <see cref="NetJson"/>) prefixed with its length.
///
/// A match: the client sends <see cref="Hello"/>, gets <see cref="Welcome"/> and a seat,
/// picks a deck (<see cref="ChooseDeck"/>) and says it's ready (<see cref="SetReady"/>).
/// A server may offer several formats; either player picks one in the lobby (<see cref="ChooseFormat"/>).
/// When both seats are ready the server starts the game (<see cref="MatchStarted"/>) and from
/// then on relays commands one way (<see cref="SendCommand"/>) and updates the other
/// (<see cref="MatchUpdate"/>), each update cut down to what that player may see.
/// </summary>
public abstract record NetMessage
{
    /// <summary>Bumped whenever messages change in a way older builds can't read.</summary>
    public const int ProtocolVersion = 3;
}

// Client → server

/// <param name="Token">The token from an earlier <see cref="Welcome"/>, to get the same seat back after a disconnect.</param>
public sealed record Hello(string Name, int Protocol, string? Token = null) : NetMessage;

public sealed record ChooseDeck(DeckSource Deck) : NetMessage;

public sealed record SetReady(bool Ready) : NetMessage;

/// <summary>Play the next game in another of the server's formats (<see cref="LobbyState.Formats"/>). Only between games.</summary>
public sealed record ChooseFormat(string FormatId) : NetMessage;

/// <summary>A game command. The server fills in <see cref="Command.Player"/> itself.</summary>
public sealed record SendCommand(Command Command) : NetMessage;

/// <summary>Start a new game with the same decks once both players asked.</summary>
public sealed record AskRematch : NetMessage;

/// <summary>Where the player is aiming right now (null: stopped); the other player sees the arrow.</summary>
/// <param name="HeldCard">The card in hand the player is holding (picked or under the mouse); the other player sees it lifted.</param>
public sealed record Aim(AimInfo? Info, int? HeldCard = null) : NetMessage;

// Server → client

/// <param name="Seat">0 or 1: the seat in the lobby (not the turn order, which is decided per game).</param>
/// <param name="Name">The name the player got (made unique if needed).</param>
/// <param name="Token">Secret for reconnecting to the same seat.</param>
public sealed record Welcome(int Seat, string Name, string Token, string ServerName) : NetMessage;

/// <summary>Who is in the lobby and how the match is set up.</summary>
/// <param name="FormatName">The chosen format's name.</param>
/// <param name="ShowDecks">Players see each other's decks in the lobby (a host option; off by default).</param>
/// <param name="FormatId">The chosen format (<see cref="FormatInfo.Id"/>).</param>
/// <param name="Formats">Every format the server offers.</param>
public sealed record LobbyState(
    IReadOnlyList<SeatInfo> Seats,
    string FormatName,
    bool Cheats,
    bool InMatch,
    bool ShowDecks = false,
    string? FormatId = null,
    IReadOnlyList<FormatInfo>? Formats = null) : NetMessage;

/// <summary>A format the server offers.</summary>
/// <param name="Id">A built-in format's id, or "none" for games without deck checks.</param>
/// <param name="Build">The game build its card data is from: a client shows cards from the same build.</param>
public sealed record FormatInfo(string Id, string Name, string? Build);

/// <param name="Name">Null for an empty seat.</param>
/// <param name="Deck">The chosen deck, if any.</param>
/// <param name="HeroClass">The deck's class once it's built.</param>
/// <param name="DeckProblems">Why the deck can't be used (empty when it's fine).</param>
/// <param name="DeckChosen">The player has a deck; with hidden decks this is all you learn about the other one.</param>
/// <param name="DeckCardIds">The deck's cards when you may see them (your own, or anyone's with "show decks").</param>
public sealed record SeatInfo(
    string? Name,
    bool Connected,
    bool Ready,
    DeckSource? Deck,
    CardClass? HeroClass,
    IReadOnlyList<string> DeckProblems,
    bool DeckChosen = false,
    IReadOnlyList<string>? DeckCardIds = null);

/// <param name="Match">Counts games on this server; a new number means a new game (rematch).</param>
/// <param name="You">Your player index in this game (0 goes first).</param>
/// <param name="Names">Player names by player index.</param>
/// <param name="FormatId">The format the game is played in (<see cref="FormatInfo.Id"/>).</param>
/// <param name="Build">The build of the game's card data, for the client to show the same cards.</param>
public sealed record MatchStarted(int Match, int You, IReadOnlyList<string> Names, bool Cheats, string? FormatId = null, string? Build = null) : NetMessage;

/// <summary>
/// A session update for this player only. <see cref="CardNames"/> names the cards the events
/// mention by id, so a client without its own card data can still write a readable log.
/// </summary>
public sealed record MatchUpdate(SessionUpdate Update, IReadOnlyDictionary<string, string> CardNames) : NetMessage;

/// <summary>Something to tell the player ("the opponent disconnected").</summary>
public sealed record Notice(string Text) : NetMessage;

/// <summary>The other player's targeting arrow (null: they stopped aiming).</summary>
public sealed record OpponentAim(AimInfo? Info, int? HeldCard = null) : NetMessage;

/// <summary>The server won't take this connection; it closes right after.</summary>
public sealed record Refused(string Reason) : NetMessage;

/// <summary>What a targeting arrow starts from.</summary>
public enum AimSource
{
    /// <summary>A minion or hero attacking: <see cref="AimInfo.SourceId"/> is the character.</summary>
    Character,

    /// <summary>A card being played: <see cref="AimInfo.SourceId"/> is the card in hand.</summary>
    HandCard,

    /// <summary>The Hero Power.</summary>
    HeroPower,
}

/// <param name="TargetId">The character under the mouse, if any (the arrow snaps to it).</param>
/// <param name="X">The mouse on the aiming player's table (1920×1080), when not over a character.</param>
/// <param name="Valid">Whether <paramref name="TargetId"/> is a target that can be chosen.</param>
public sealed record AimInfo(AimSource Source, int SourceId, int? TargetId, float X, float Y, bool Valid);
