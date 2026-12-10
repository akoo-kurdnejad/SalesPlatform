using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Framework.Application.Idempotency;

/// <summary>
/// Computes the fingerprint that decides whether a repeated idempotent command has "the same content" (ADR-0013).
/// </summary>
/// <remarks>
/// The command is serialized to canonical JSON, never taken from the raw request body:
/// <list type="bullet">
/// <item>the public properties of every object (the command and every nested type) sorted ordinally by name, so the
/// declaration order of properties does not matter; list items stay in the order sent;</item>
/// <item><see cref="IIdempotentCommand.IdempotencyKey"/> and <see cref="IIdempotentCommand.IdempotencyScope"/> are left out
/// (the key is what is being compared against, the scope is part of the lookup);</item>
/// <item>decimals are normalized, so <c>1.5</c> and <c>1.50</c> are equal; strings are compared exactly as sent.</item>
/// </list>
/// The result is <c>"v1:"</c> followed by the lowercase hex SHA-256 of the UTF-8 JSON (67 characters).
/// Renaming, adding or removing a property changes the fingerprint, so it needs a new version prefix (as does changing
/// any of these rules); reordering properties does not.
/// </remarks>
public static class IdempotencyFingerprint
{
    private const string Version = "v1:";

    private static readonly JsonSerializerOptions Options = CreateOptions();

    /// <summary>Returns the versioned fingerprint of <paramref name="command"/>.</summary>
    public static string Compute(IIdempotentCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        var json = JsonSerializer.SerializeToUtf8Bytes(command, command.GetType(), Options);
        return Version + Convert.ToHexStringLower(SHA256.HashData(json));
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(CanonicalizeObject);

        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = resolver,
            WriteIndented = false,
        };
        options.Converters.Add(new NormalizedDecimalConverter());
        options.MakeReadOnly();
        return options;
    }

    private static void CanonicalizeObject(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Kind != JsonTypeInfoKind.Object)
            return;

        if (typeof(IIdempotentCommand).IsAssignableFrom(typeInfo.Type))
        {
            for (var i = typeInfo.Properties.Count - 1; i >= 0; i--)
            {
                var name = typeInfo.Properties[i].Name;
                if (name is nameof(IIdempotentCommand.IdempotencyKey) or nameof(IIdempotentCommand.IdempotencyScope))
                    typeInfo.Properties.RemoveAt(i);
            }
        }

        // Every object, not only the command: declaration order of properties must not change the fingerprint.
        var ordered = typeInfo.Properties.OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
        for (var order = 0; order < ordered.Count; order++)
            ordered[order].Order = order;
    }

    /// <summary>Writes a decimal without trailing zeros, so the scale of a value does not change the fingerprint.</summary>
    private sealed class NormalizedDecimalConverter : JsonConverter<decimal>
    {
        // Dividing by 1 with the maximum scale yields the same value with the smallest scale (1.50m -> 1.5m).
        private const decimal NormalizingDivisor = 1.000000000000000000000000000000000m;

        public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.GetDecimal();

        public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options)
        {
            ArgumentNullException.ThrowIfNull(writer);
            writer.WriteNumberValue(value / NormalizingDivisor);
        }
    }
}
