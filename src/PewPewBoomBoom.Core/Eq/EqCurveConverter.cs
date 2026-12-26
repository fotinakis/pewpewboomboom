using System.Text.Json;
using System.Text.Json.Serialization;

namespace PewPewBoomBoom.Core.Eq;

/// <summary>Keeps a curve as a plain list of gains.</summary>
public sealed class EqCurveConverter : JsonConverter<EqCurve>
{
    public override EqCurve Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(JsonSerializer.Deserialize<double[]>(ref reader, options) ?? []);

    public override void Write(Utf8JsonWriter writer, EqCurve value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value.Gains, options);
}
