using System.Text.RegularExpressions;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Hosting;

namespace BrewStone.Client.Ui;

/// <summary>Russian names for the engine's enums, card text formatting and error messages.</summary>
public static partial class Texts
{
    public static string ClassName(CardClass cardClass) => cardClass switch
    {
        CardClass.Druid => "Друид",
        CardClass.Hunter => "Охотник",
        CardClass.Mage => "Маг",
        CardClass.Paladin => "Паладин",
        CardClass.Priest => "Жрец",
        CardClass.Rogue => "Разбойник",
        CardClass.Shaman => "Шаман",
        CardClass.Warlock => "Чернокнижник",
        CardClass.Warrior => "Воин",
        _ => "Нейтральная",
    };

    public static string RaceName(Race race) => race switch
    {
        Race.Beast => "Зверь",
        Race.Demon => "Демон",
        Race.Dragon => "Дракон",
        Race.Elemental => "Элементаль",
        Race.Mechanical => "Механизм",
        Race.Murloc => "Мурлок",
        Race.Pirate => "Пират",
        Race.Totem => "Тотем",
        Race.All => "Все",
        _ => "",
    };

    public static string TypeName(CardType type) => type switch
    {
        CardType.Minion => "Существо",
        CardType.Spell => "Заклинание",
        CardType.Weapon => "Оружие",
        CardType.HeroPower => "Сила героя",
        CardType.Hero => "Герой",
        _ => "",
    };

    public static IEnumerable<string> KeywordNames(Keyword keywords)
    {
        if (keywords.HasFlag(Keyword.Taunt)) yield return "Провокация";
        if (keywords.HasFlag(Keyword.Charge)) yield return "Рывок";
        if (keywords.HasFlag(Keyword.Rush)) yield return "Натиск";
        if (keywords.HasFlag(Keyword.Echo)) yield return "Эхо";
        if (keywords.HasFlag(Keyword.DivineShield)) yield return "Божественный щит";
        if (keywords.HasFlag(Keyword.Windfury)) yield return "Неистовство ветра";
        if (keywords.HasFlag(Keyword.Stealth)) yield return "Маскировка";
        if (keywords.HasFlag(Keyword.Poisonous)) yield return "Яд";
        if (keywords.HasFlag(Keyword.Lifesteal)) yield return "Похищение жизни";
        if (keywords.HasFlag(Keyword.Freeze)) yield return "Заморозка";
        if (keywords.HasFlag(Keyword.CantAttack)) yield return "Не может атаковать";
        if (keywords.HasFlag(Keyword.Elusive)) yield return "Неуязвимо для заклинаний";
    }

    /// <summary>
    /// Card text as BBCode: non-breaking spaces from the localized data, Jade Golem sizes
    /// and keywords in bold.
    /// </summary>
    public static string CardText(CardInfo card, PlayerView? owner = null)
    {
        var text = card.Text.Replace("характе-ристики", "характеристики").Replace('_', '\u00a0');

        // "@" splits the text into a version with numbers filled in ({0}: the next Jade Golem)
        // and a plain one; elsewhere (Spellstones) it starts the upgrade hint.
        var at = text.IndexOf('@');
        if (at >= 0)
        {
            // Progress cards have three parts: rules, remaining amount, ready.
            // Neither progress suffix belongs to the printed text.
            if (text.IndexOf('@', at + 1) >= 0 && text.AsSpan(at).Contains("{0}", StringComparison.Ordinal))
                text = text[..at];
            else text = text.Contains('{')
                ? owner is not null ? text[..at] : text[(at + 1)..]
                : text.Replace("@", " ");
        }

        text = Escape(text);
        text = owner is not null
            ? text.Replace("{0}", $"{owner.NextJade}/{owner.NextJade}").Replace("{1}", $"{owner.NextJade}/{owner.NextJade}")
            : Placeholders.Replace(text, ""); // nobody to count for: no "{0}" on the card

        text = Keywords.Replace(text, "[b]$1[/b]");
        // "Боевой клич и предсмертный хрип": the second keyword is lowercase (Xaril).
        text = SecondKeyword.Replace(text, "[/b] и [b]$1[/b]");

        return text.Trim();
    }

    private static readonly string[] BoldWords =
    {
        "Боевой клич", "Предсмертный хрип", "Провокация", "Провокацией", "Рывок", "Рывком",
        "Божественный щит", "Божественным щитом", "Неистовство ветра", "Маскировка", "Маскировкой",
        "Похищение жизни", "Яд", "Секрет", "Серия приемов", "Перегрузка", "Выберите эффект",
        "Исступление", "Задача", "Награда", "Раскопайте", "Адаптируется", "Адаптация",
        "Натиск", "Натиском", "Магнетизм", "Сверхурон", "Эхо",
        "Rush", "Magnetic", "Overkill", "Echo",
        "Battlecry", "Deathrattle", "Taunt", "Charge", "Divine Shield", "Windfury", "Stealth",
        "Poisonous", "Lifesteal", "Secret", "Combo", "Overload", "Choose One", "Enrage", "Discover", "Adapt",
    };

    private static readonly Regex Placeholders = new(@"\s*\{\d\}", RegexOptions.Compiled);

    private static readonly Regex SecondKeyword = new(
        @"\[/b\] и (" + string.Join("|", BoldWords.Where(w => char.IsUpper(w[0]) && w[0] > 'z')
            .Select(w => char.ToLowerInvariant(w[0]) + w[1..]).OrderByDescending(w => w.Length).Select(Regex.Escape)) + @")\b",
        RegexOptions.Compiled);

    private static readonly Regex Keywords = new(
        @"\b(" + string.Join("|", BoldWords.OrderByDescending(w => w.Length).Select(Regex.Escape)) + @")\b",
        RegexOptions.Compiled);

    /// <summary>BBCode text without its tags (for measuring it).</summary>
    public static string StripBbcode(string text) => Regex.Replace(text, @"\[[^\]]*\]", "");

    /// <summary>Makes text safe to put into BBCode.</summary>
    public static string Escape(string text)
    {
        var builder = new System.Text.StringBuilder(text.Length);
        foreach (var c in text)
        {
            builder.Append(c switch
            {
                '[' => "[lb]",
                ']' => "[rb]",
                _ => c.ToString(),
            });
        }

        return builder.ToString();
    }

    /// <summary>Engine messages are in English; the common ones get a translation.</summary>
    public static string Error(string message)
    {
        if (Errors.TryGetValue(message, out var translated))
            return translated;
        if (message.StartsWith("Engine error", StringComparison.Ordinal))
            return "Ошибка движка: " + message["Engine error: ".Length..];
        if (message.Contains("isn't implemented yet"))
            return message.Replace(" isn't implemented yet.", " ещё не реализована.");
        if (message.StartsWith("A deck needs 30 cards", StringComparison.Ordinal))
            return message.Replace("A deck needs 30 cards, this one has", "В колоде должно быть 30 карт, а здесь");
        if (message.StartsWith("A deck containing ", StringComparison.Ordinal) && message.EndsWith(" must contain only that card.", StringComparison.Ordinal))
            return "Колода с этой картой должна состоять только из неё.";
        if (CopiesLimit().Match(message) is { Success: true } copies)
            return $"{copies.Groups[1].Value}: {copies.Groups[2].Value} копии, можно не больше {copies.Groups[3].Value}.";
        if (message.EndsWith(" can't be put in a deck.", StringComparison.Ordinal))
            return message.Replace(" can't be put in a deck.", " нельзя положить в колоду.");
        if (OtherClass().Match(message) is { Success: true } other
            && Enum.TryParse<CardClass>(other.Groups[2].Value, out var otherClass))
            return $"{other.Groups[1].Value} — карта класса «{ClassName(otherClass)}».";
        if (message.Contains("is not allowed in"))
            return message.Replace(" is not allowed in ", " не разрешена в формате ");
        if (message.StartsWith("Unknown cards in the deck code", StringComparison.Ordinal))
            return "В коде колоды есть карты, которых нет в данных карт (нужен другой билд).";
        return message;
    }

    private static readonly Dictionary<string, string> Errors = new()
    {
        ["Not enough mana."] = "Недостаточно маны.",
        ["Your board is full."] = "На столе нет места.",
        ["The board is full."] = "На столе нет места.",
        ["There are no valid targets."] = "Нет подходящих целей.",
        ["There are no enemy minions."] = "У противника нет существ.",
        ["Not enough enemy minions."] = "У противника слишком мало существ.",
        ["Not enough minions."] = "На столе слишком мало существ.",
        ["This card can't be played."] = "Эту карту нельзя разыграть.",
        ["You need a weapon."] = "Нужно оружие.",
        ["Choose a target."] = "Выберите цель.",
        ["Invalid target."] = "Неподходящая цель.",
        ["You can't target a minion with Stealth."] = "Нельзя выбрать целью существо с «Маскировкой».",
        ["That character is Immune."] = "У этого персонажа «Неуязвимость».",
        ["You already have that Secret."] = "Такой секрет уже есть.",
        ["You can't have more Secrets."] = "Больше секретов нельзя.",
        ["That card is not in your hand."] = "Этой карты нет в руке.",
        ["This card doesn't take a target."] = "Эта карта не выбирает цель.",
        ["You have already used your Hero Power this turn."] = "Сила героя уже использована.",
        ["That character is frozen."] = "Персонаж заморожен.",
        ["That character has no attack."] = "У персонажа нет атаки.",
        ["That character has already attacked this turn."] = "Персонаж уже атаковал в этом ходу.",
        ["That minion can't attack this turn."] = "Существо не может атаковать в этом ходу.",
        ["That character can't attack."] = "Персонаж не может атаковать.",
        ["You can only attack enemy characters."] = "Атаковать можно только противника.",
        ["You can't attack a minion with Stealth."] = "Нельзя атаковать существо с «Маскировкой».",
        ["It's not your turn."] = "Сейчас не ваш ход.",
        ["The game is over."] = "Игра окончена.",
        ["Make your choice first."] = "Сначала сделайте выбор.",
        ["Nothing to answer right now."] = "Сейчас нечего выбирать.",
        ["Finish the choice first."] = "Сначала нужно закончить выбор.",
        ["Waiting for the other player's choice."] = "Ждём выбора другого игрока.",
        ["Cheats are off in this game."] = "Читы в этой партии выключены.",
        ["That player is controlled by a bot."] = "Этим игроком управляет бот.",
        ["Hero powers can't be put into a hand."] = "Силу героя нельзя взять в руку.",
        ["Paste a deck code or pick another deck."] = "Вставьте код колоды или выберите другую колоду.",
        ["That doesn't look like a deck code."] = "Это не похоже на код колоды.",
        ["The deck code is cut off."] = "Код колоды обрезан.",
        ["The deck code is broken."] = "Код колоды повреждён.",
        ["The deck code is damaged and couldn't be repaired."] = "Код колоды повреждён, и исправить его не получилось.",
        ["The deck code has no hero."] = "В коде колоды нет героя.",
        ["Unsupported deck code version."] = "Неизвестная версия кода колоды.",
    };

    [GeneratedRegex(@"^(.+): (\d+) copies, at most (\d+) allowed\.$")]
    private static partial Regex CopiesLimit();

    [GeneratedRegex(@"^(.+) is a (\w+) card\.$")]
    private static partial Regex OtherClass();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    public static string OneLine(string text) => Spaces().Replace(text.Replace('_', ' '), " ").Trim();
}
