using System.Text.Json;

namespace BrewStone.Engine.Cards.Loading;

/// <summary>
/// Reads fields of one JSON object and records readable errors with a path
/// ("basic.json: CS2_029 (Fireball): effects[0]: unknown field 'ammount'").
/// Fields that are never read are reported as unknown, which catches typos.
/// </summary>
internal sealed class JsonFields
{
    private readonly JsonElement _element;
    private readonly List<string> _errors;
    private readonly HashSet<string> _read = new();

    public string Path { get; }

    public bool IsValid { get; }

    public JsonFields(JsonElement element, string path, List<string> errors)
    {
        _element = element;
        _errors = errors;
        Path = path;
        IsValid = element.ValueKind == JsonValueKind.Object;
        if (!IsValid)
            Error("expected an object");
    }

    public void Error(string message) => _errors.Add($"{Path}: {message}");

    public bool Has(string name) => IsValid && _element.TryGetProperty(name, out _);

    /// <summary>What kind of value a field has, without marking it as read.</summary>
    public JsonValueKind KindOf(string name) =>
        IsValid && _element.TryGetProperty(name, out var value) ? value.ValueKind : JsonValueKind.Undefined;

    /// <summary>Fields of a nested object (marks it as read).</summary>
    public JsonFields Child(string name) =>
        new(Get(name) ?? default, $"{Path}: {name}", _errors);

    /// <summary>Names of the fields present in the object.</summary>
    public IEnumerable<string> FieldNames =>
        IsValid ? _element.EnumerateObject().Select(p => p.Name) : Enumerable.Empty<string>();

    /// <summary>The raw value of a field (marks it as read).</summary>
    public JsonElement? Raw(string name) => Get(name);

    private JsonElement? Get(string name)
    {
        _read.Add(name);
        if (!IsValid || !_element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        return value;
    }

    public string? String(string name, bool required = false)
    {
        var value = Get(name);
        if (value is null)
        {
            if (required)
                Error($"missing required field '{name}'");
            return null;
        }

        if (value.Value.ValueKind != JsonValueKind.String)
        {
            Error($"'{name}' must be a string");
            return null;
        }

        return value.Value.GetString();
    }

    public int Int(string name, int defaultValue = 0, bool required = false)
    {
        var value = Get(name);
        if (value is null)
        {
            if (required)
                Error($"missing required field '{name}'");
            return defaultValue;
        }

        if (value.Value.ValueKind != JsonValueKind.Number || !value.Value.TryGetInt32(out var number))
        {
            Error($"'{name}' must be a whole number");
            return defaultValue;
        }

        return number;
    }

    public int? IntOrNull(string name) => Has(name) ? Int(name) : null;

    public IReadOnlyList<T> EnumList<T>(string name) where T : struct, System.Enum
    {
        var value = Get(name);
        if (value is null)
            return Array.Empty<T>();

        if (value.Value.ValueKind != JsonValueKind.Array)
        {
            Error($"'{name}' must be a list");
            return Array.Empty<T>();
        }

        var result = new List<T>();
        foreach (var item in value.Value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && ParseEnum<T>(name, item.GetString()!) is { } parsed)
                result.Add(parsed);
            else if (item.ValueKind != JsonValueKind.String)
                Error($"'{name}' must contain only strings");
        }

        return result;
    }

    public IReadOnlyList<string> StringList(string name)
    {
        var value = Get(name);
        if (value is null)
            return Array.Empty<string>();

        if (value.Value.ValueKind != JsonValueKind.Array
            || value.Value.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
        {
            Error($"'{name}' must be a list of strings");
            return Array.Empty<string>();
        }

        return value.Value.EnumerateArray().Select(item => item.GetString()!).ToList();
    }

    public bool Bool(string name, bool defaultValue = false)
    {
        var value = Get(name);
        if (value is null)
            return defaultValue;

        if (value.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            Error($"'{name}' must be true or false");
            return defaultValue;
        }

        return value.Value.GetBoolean();
    }

    public T Enum<T>(string name, T defaultValue) where T : struct, System.Enum =>
        EnumOrNull<T>(name) ?? defaultValue;

    public T? EnumOrNull<T>(string name, bool required = false) where T : struct, System.Enum
    {
        var text = String(name, required);
        return text is null ? null : ParseEnum<T>(name, text);
    }

    private T? ParseEnum<T>(string name, string text) where T : struct, System.Enum
    {
        // Only accept names, not numbers or comma lists that Enum.TryParse also allows.
        if (text.Length > 0 && char.IsLetter(text[0])
            && System.Enum.TryParse<T>(text, ignoreCase: true, out var parsed)
            && System.Enum.IsDefined(parsed))
            return parsed;

        var options = string.Join(", ", System.Enum.GetNames<T>().Select(CamelCase));
        Error($"'{name}': unknown value '{text}'. Expected one of: {options}");
        return null;
    }

    public Keyword Keywords(string name)
    {
        var value = Get(name);
        if (value is null)
            return Keyword.None;

        if (value.Value.ValueKind != JsonValueKind.Array)
        {
            Error($"'{name}' must be a list, e.g. [\"taunt\"]");
            return Keyword.None;
        }

        var result = Keyword.None;
        foreach (var item in value.Value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                Error($"'{name}' must contain only strings");
                continue;
            }

            if (ParseEnum<Keyword>(name, item.GetString()!) is { } keyword && keyword != Keyword.None)
                result |= keyword;
        }

        return result;
    }

    public IEnumerable<JsonFields> Objects(string name)
    {
        var value = Get(name);
        if (value is null)
            yield break;

        if (value.Value.ValueKind != JsonValueKind.Array)
        {
            Error($"'{name}' must be a list");
            yield break;
        }

        var index = 0;
        foreach (var item in value.Value.EnumerateArray())
            yield return new JsonFields(item, $"{Path}: {name}[{index++}]", _errors);
    }

    /// <summary>Reports fields that were present but never read.</summary>
    public void CheckUnknownFields()
    {
        if (!IsValid)
            return;

        foreach (var property in _element.EnumerateObject())
        {
            if (!_read.Contains(property.Name))
                Error($"unknown field '{property.Name}'");
        }
    }

    public static string CamelCase(string name) => char.ToLowerInvariant(name[0]) + name[1..];
}
