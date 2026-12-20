using BLL;

namespace Static_X.Tests;

/// <summary>Provides a test-only DNI lookup key and distinct valid DNI values for ficha creation.</summary>
internal static class TestDni
{
    /// <summary>Deterministic base64 32-byte key used only by tests.</summary>
    public static readonly string Key = Convert.ToBase64String(Enumerable.Repeat((byte)81, 32).ToArray());

    /// <summary>Configured lookup for services built directly in tests.</summary>
    public static readonly StudentDniLookup Lookup = new(Key);

    private static int next = 30_000_000;

    /// <summary>Returns a fresh valid 8-digit DNI so repeated fichas never collide.</summary>
    public static string Next() => Interlocked.Increment(ref next).ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Adds a fresh DNI to HTTP bodies that create a new ficha, leaving every other request untouched.</summary>
internal static class TestDniBodies
{
    /// <summary>Returns the body with a generated DNI when it creates a ficha and does not set one already.</summary>
    public static object? WithDni(string route, object? body)
    {
        if (body is null) return null;
        var path = route.Split('?')[0];
        if (path is not ("/api/students" or "/api/accounts/invitations")) return body;
        if (System.Text.Json.JsonSerializer.SerializeToNode(body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))
            is not System.Text.Json.Nodes.JsonObject json || json["dni"] is not null) return body;
        if (path == "/api/accounts/invitations" && (json["studentId"] is not null || json["role"]?.ToString() != "3" ||
            string.IsNullOrWhiteSpace(json["firstName"]?.ToString()))) return body;
        json["dni"] = TestDni.Next();
        return json;
    }
}
