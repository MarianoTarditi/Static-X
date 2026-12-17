namespace Static_X.API.Integrations.Ai;

/// <summary>Validates the remote routine provider configuration without exposing credential values.</summary>
public sealed class RoutineAiOptions
{
    private RoutineAiOptions(string apiKey, string model, int timeoutSeconds)
    {
        ApiKey = apiKey;
        Model = model;
        TimeoutSeconds = timeoutSeconds;
    }

    public string ApiKey { get; }
    public string Model { get; }
    public int TimeoutSeconds { get; }

    /// <summary>Selects local generation when disabled and fails startup for incomplete enabled settings.</summary>
    public static RoutineAiOptions? Load(IConfiguration configuration)
    {
        var section = configuration.GetSection("RoutineAi");
        if (section["Enabled"] is not { Length: > 0 } enabled) return null;
        if (!bool.TryParse(enabled, out var active)) throw new InvalidOperationException("RoutineAi:Enabled is invalid.");
        if (!active) return null;
        if (string.IsNullOrWhiteSpace(section["ApiKey"])) throw new InvalidOperationException("RoutineAi:ApiKey is required.");
        var model = section["Model"] ?? "gemini-3.8-flash";
        if (string.IsNullOrWhiteSpace(model) || model.Length > 200 || model.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '.')))
            throw new InvalidOperationException("RoutineAi:Model is invalid.");
        var timeout = 75;
        if (section["TimeoutSeconds"] is { Length: > 0 } value && (!int.TryParse(value, out timeout) || timeout is < 60 or > 90))
            throw new InvalidOperationException("RoutineAi:TimeoutSeconds is invalid.");
        return new RoutineAiOptions(section["ApiKey"]!, model, timeout);
    }
}
