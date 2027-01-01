using System.Reflection;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Nodes;
using MagpieMcp.Api.Models.Configuration;

namespace MagpieMcp.Api.Services;

/// <summary>
/// A tool parameter with its type resolved, so the same definition produces the schema shown to
/// the client, validates an incoming value and stores it already converted for the steps.
/// </summary>
public sealed class ToolParameter
{
    private static readonly JsonSerializerOptions WireOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public ToolParameter()
    {
    }

    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public Type Type { get; init; } = typeof(object);

    /// <summary>
    /// Resolves the type name from configuration. A misconfiguration is a startup error:
    /// unknown type, or a type this server cannot describe (lists, objects, ...).
    /// </summary>
    public static ToolParameter FromModel(ToolParameterModel model)
    {
        var type = ResolveType(model.Type)
            ?? throw new InvalidOperationException(
                $"Parameter '{model.Name}': type '{model.Type}' was not found. Use a full type name.");

        var supported = type == typeof(string) || type == typeof(bool)
            || IsInteger(type)
            || type.IsEnum;
        if (!supported)
            throw new InvalidOperationException(
                $"Parameter '{model.Name}': type '{model.Type}' is not supported. Use an integer, System.String, System.Boolean or an enum.");

        return new ToolParameter
        {
            Name = model.Name,
            Description = model.Description,
            Type = type,
        };
    }

    private static Type? ResolveType(string name)
    {
        if (Type.GetType(name, throwOnError: false) is { } byName)
            return byName;

        // Project types without an assembly-qualified name.
        return AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType(name))
            .SingleOrDefault(found => found is not null);
    }

    private static bool IsInteger(Type type)
        => type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte);

    /// <summary>The schema node for this parameter, as the client sees it.</summary>
    public JsonObject ToSchema()
    {
        var schema = new JsonObject();

        if (Type.IsEnum)
        {
            schema["type"] = "string";
            schema["enum"] = new JsonArray(Enum.GetNames(Type).Select(name => (JsonNode?)JsonValue.Create(name)).ToArray());
        }
        else if (IsInteger(Type))
        {
            schema["type"] = "integer";
        }
        else
        {
            schema["type"] = Type == typeof(bool) ? "boolean" : "string";
        }

        return schema;
    }

    /// <summary>
    /// Converts one incoming JSON value, or returns null when the client sent an explicit null,
    /// which counts as "not sent". A value that does not fit the type fails.
    /// </summary>
    public object? Convert(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null)
            return null;

        object? converted;
        try
        {
            converted = JsonSerializer.Deserialize(value, Type, WireOptions);
        }
        catch (JsonException exception)
        {
            throw new ArgumentException(
                $"Parameter '{Name}': value {value} is not a valid {Type.Name}.", Name, exception);
        }

        // The JSON converter takes any number for an enum, defined or not.
        if (converted is not null && Type.IsEnum && !Enum.IsDefined(Type, converted))
            throw new ArgumentException($"Parameter '{Name}': value {value} is not one of: {string.Join(", ", Enum.GetNames(Type))}.", Name);

        return converted;
    }
}

/// <summary>
/// The arguments of one tool call, already validated and converted: <c>args.Get&lt;int&gt;("page")</c>.
/// </summary>
public sealed class ToolArguments
{
    public const int DefaultResultsCount = 10;
    public const int DefaultMaxResultsCount = 25;

    private readonly Dictionary<string, object?> _values;

    private ToolArguments(Dictionary<string, object?> values) => _values = values;

    public static ToolArguments Empty { get; } = new(new Dictionary<string, object?>());

    /// <summary>Arguments with already converted values, for callers that have no JSON to parse.</summary>
    public static ToolArguments FromValues(IReadOnlyDictionary<string, object?> values)
        => values.Count > 0 ? new(new Dictionary<string, object?>(values)) : Empty;

    /// <summary>
    /// Validates a call. Parameters the tool did not declare, and declared values that do not
    /// convert, are rejected here so no step sees an unvalidated argument.
    /// </summary>
    public static ToolArguments Parse(IDictionary<string, JsonElement>? raw, IReadOnlyList<ToolParameter> parameters)
    {
        var declared = parameters.Select(parameter => parameter.Name).ToHashSet();
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);

        foreach (var (name, value) in raw ?? new Dictionary<string, JsonElement>())
        {
            if (!declared.Contains(name))
                throw new ArgumentException($"Argument '{name}' is not accepted by this tool.", nameof(raw));

            values[name] = parameters.Single(parameter => parameter.Name == name).Convert(value);
        }

        return values.Count > 0 ? new ToolArguments(values) : Empty;
    }

    /// <summary>A declared value; throws when it was not sent, so use it only for required arguments.</summary>
    public T Get<T>(string name)
        => _values.TryGetValue(name, out var value) && value is not null
            ? (T)value
            : throw new KeyNotFoundException($"Argument '{name}' was not provided.");

    public T? GetOrDefault<T>(string name, T? fallback)
        => _values.TryGetValue(name, out var value) && value is not null ? (T)value : fallback;

    /// <summary>The value as text for a URL, or null when it was not sent.</summary>
    public string? Text(string name)
        => _values.TryGetValue(name, out var value) && value is not null
            ? Convert.ToString(value, CultureInfo.InvariantCulture)
            : null;
}
