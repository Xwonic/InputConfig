using System.Text.Json;
using System.Text.Json.Serialization;
using InputConfig.Core.Models;

namespace InputConfig.Core.Json;

/// <summary>Swift's default JSONEncoder writes a Date as seconds since 2001-01-01 UTC.</summary>
public sealed class SwiftDateConverter : JsonConverter<DateTime>
{
    private static readonly DateTime Ref = new(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public override DateTime Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) =>
        r.TokenType == JsonTokenType.String ? DateTime.Parse(r.GetString()!).ToUniversalTime() : Ref.AddSeconds(r.GetDouble());
    public override void Write(Utf8JsonWriter w, DateTime v, JsonSerializerOptions o) =>
        w.WriteNumberValue((v.ToUniversalTime() - Ref).TotalSeconds);
}

/// <summary>A row (binding or output) this build cannot read, typically one a newer Mac version wrote, is kept as raw JSON and
/// written back unchanged, so saving a preset here never deletes it. The Mac app does the same.</summary>
public sealed class TolerantConverter<T> : JsonConverter<T> where T : class, IRawHolder, new()
{
    private JsonSerializerOptions? _inner;
    private JsonSerializerOptions Inner => _inner ??= PresetJson.Create(excluding: typeof(T));

    public override T? Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
    {
        using var doc = JsonDocument.ParseValue(ref r);
        var el = doc.RootElement.Clone();
        try { return el.Deserialize<T>(Inner); }
        catch (JsonException) { return new T { Raw = el }; }
    }

    public override void Write(Utf8JsonWriter w, T v, JsonSerializerOptions o)
    {
        if (v.Raw is { } raw) raw.WriteTo(w);
        else JsonSerializer.Serialize(w, v, Inner);
    }
}

public static class PresetJson
{
    public static readonly JsonSerializerOptions Options = Create();

    public static JsonSerializerOptions Create(Type? excluding = null)
    {
        var o = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            WriteIndented = false,
        };
        o.Converters.Add(new RawEnumConverterFactory());
        o.Converters.Add(new SwiftDateConverter());
        if (excluding != typeof(BindingModel)) o.Converters.Add(new TolerantConverter<BindingModel>());
        if (excluding != typeof(OutputAction)) o.Converters.Add(new TolerantConverter<OutputAction>());
        return o;
    }

    public static Preset? Read(string json) => JsonSerializer.Deserialize<Preset>(json, Options);
    public static string Write(Preset p) => JsonSerializer.Serialize(p, Options);
}
