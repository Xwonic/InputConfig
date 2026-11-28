using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace InputConfig.Core.Json;

/// <summary>The string a Swift enum case is stored as in a preset file. The first value is the one
/// written; the rest are spellings that are also accepted when reading.</summary>
[AttributeUsage(AttributeTargets.Field, AllowMultiple = false)]
public sealed class RawAttribute : Attribute
{
    public string[] Values { get; }
    public RawAttribute(params string[] values) => Values = values;
}

/// <summary>Reads and writes enums by their Swift raw value. An enum with no Raw attributes (MouseAxis, whose
/// raw value is an Int) is left to the default numeric handling. A value this build does not know throws, so the
/// row holding it is kept as raw JSON instead of being lost (see <see cref="TolerantConverter{T}"/>).</summary>
public sealed class RawEnumConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type t) =>
        t.IsEnum && t.GetFields(BindingFlags.Public | BindingFlags.Static).Any(f => f.GetCustomAttribute<RawAttribute>() != null);

    public override JsonConverter CreateConverter(Type t, JsonSerializerOptions o)
    {
        // Nullable enum properties are handled by System.Text.Json, which wraps this converter.
        return (JsonConverter)Activator.CreateInstance(typeof(Conv<>).MakeGenericType(t))!;
    }

    private sealed class Conv<T> : JsonConverter<T> where T : struct, Enum
    {
        private readonly Dictionary<string, T> _read = new();
        private readonly Dictionary<T, string> _write = new();

        public Conv()
        {
            foreach (var f in typeof(T).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                var raw = f.GetCustomAttribute<RawAttribute>();
                if (raw == null) continue;
                var v = (T)f.GetValue(null)!;
                _write[v] = raw.Values[0];
                foreach (var s in raw.Values) _read[s] = v;
            }
        }

        public override T Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            var s = r.GetString() ?? throw new JsonException("null enum");
            return _read.TryGetValue(s, out var v) ? v : throw new JsonException($"Unknown {typeof(T).Name} '{s}'");
        }

        public override void Write(Utf8JsonWriter w, T v, JsonSerializerOptions o) =>
            w.WriteStringValue(_write.TryGetValue(v, out var s) ? s : v.ToString());
    }
}
