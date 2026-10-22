using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;

namespace BrewStone.Net;

/// <summary>
/// JSON for network messages. Abstract types (messages, commands, updates, prompts and game
/// events) are written with a "$t" property holding the concrete type's name; every concrete
/// type of those families is registered automatically, so new events need no extra code.
/// </summary>
public static class NetJson
{
    private static readonly Type[] Families =
    {
        typeof(NetMessage),
        typeof(Command),
        typeof(SessionUpdate),
        typeof(Prompt),
        typeof(GameEvent),
    };

    public static JsonSerializerOptions Options { get; } = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { RegisterDerivedTypes } },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static byte[] Serialize(NetMessage message) => JsonSerializer.SerializeToUtf8Bytes(message, Options);

    public static NetMessage Deserialize(ReadOnlySpan<byte> json) =>
        JsonSerializer.Deserialize<NetMessage>(json, Options) ?? throw new JsonException("Empty message.");

    private static void RegisterDerivedTypes(JsonTypeInfo info)
    {
        if (!Families.Contains(info.Type))
            return;

        info.PolymorphismOptions = new JsonPolymorphismOptions
        {
            TypeDiscriminatorPropertyName = "$t",
            UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization,
        };

        foreach (var type in info.Type.Assembly.GetTypes()
                     .Where(t => t is { IsAbstract: false, IsClass: true } && info.Type.IsAssignableFrom(t))
                     .OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            info.PolymorphismOptions.DerivedTypes.Add(new JsonDerivedType(type, type.Name));
        }
    }
}
