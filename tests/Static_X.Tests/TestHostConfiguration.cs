using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http;

[assembly: HostingStartup(typeof(Static_X.Tests.TestHostConfiguration))]

namespace Static_X.Tests;

/// <summary>Releases process-wide roots that otherwise keep every disposed in-memory test host alive.</summary>
/// <remarks>
/// Disposed WebApplicationFactory hosts stayed reachable through roots that outlive the host: the Development
/// user-secrets FileSystemWatcher (reloadOnChange), the IHttpClientFactory handler expiry timer, and the
/// replenishment timer of the endpoint limiter owned by RateLimitingMiddleware, which ASP.NET Core never disposes and
/// which references the whole request pipeline. Timers and the watcher also capture an ExecutionContext carrying
/// HostFactoryResolver's HostingListener, which references the factory. Across the full suite the test host grew past
/// 4 GB and the runtime failed fast with "Releasing the double mapped memory failed". Only test hosts are affected:
/// the API itself is unchanged, and no test relies on configuration reload or handler rotation.
/// </remarks>
public sealed class TestHostConfiguration : IHostingStartup
{
    /// <summary>Registers the settings before any test host is built.</summary>
    [ModuleInitializer]
    internal static void Initialize()
    {
        Environment.SetEnvironmentVariable("DOTNET_hostBuilder__reloadConfigOnChange", "false");
        // Every new ficha requires a DNI, so test hosts always have a deterministic, test-only lookup key.
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("StudentDni__LookupKey")))
            Environment.SetEnvironmentVariable("StudentDni__LookupKey", TestDni.Key);
        const string HostingStartupVariable = "ASPNETCORE_HOSTINGSTARTUPASSEMBLIES";
        var testAssembly = typeof(TestHostConfiguration).Assembly.GetName().Name!;
        var existing = Environment.GetEnvironmentVariable(HostingStartupVariable);
        var registered = string.IsNullOrWhiteSpace(existing)
            ? testAssembly
            : existing.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(testAssembly, StringComparer.OrdinalIgnoreCase)
                ? existing
                : $"{existing};{testAssembly}";
        Environment.SetEnvironmentVariable(HostingStartupVariable, registered);
    }

    /// <summary>Disables HTTP handler rotation and installs the host-release startup filter.</summary>
    public void Configure(IWebHostBuilder builder) => builder.ConfigureServices(services =>
    {
        services.ConfigureAll<HttpClientFactoryOptions>(options => options.HandlerLifetime = Timeout.InfiniteTimeSpan);
        services.AddSingleton<IStartupFilter, ReleaseTestHostStartupFilter>();
    });

    /// <summary>Detaches the hosting listener and disposes rate limiters when the test host stops.</summary>
    private sealed class ReleaseTestHostStartupFilter : IStartupFilter
    {
        private static readonly object? CurrentListener = typeof(WebApplicationFactory<>).Assembly
            .GetType("Microsoft.Extensions.Hosting.HostFactoryResolver+HostingListener")?
            .GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
            .FirstOrDefault(field => field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(AsyncLocal<>))?
            .GetValue(null);

        /// <summary>Clears the ambient listener before the pipeline is built and schedules limiter disposal.</summary>
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            CurrentListener?.GetType().GetProperty("Value")?.SetValue(CurrentListener, null);
            var server = app.ApplicationServices.GetRequiredService<IServer>();
            var lifetime = app.ApplicationServices.GetRequiredService<IHostApplicationLifetime>();
            var limiters = new List<IAsyncDisposable>();
            lifetime.ApplicationStarted.Register(() => limiters.AddRange(FindRateLimiters(server)));
            lifetime.ApplicationStopped.Register(() =>
            {
                foreach (var limiter in limiters) limiter.DisposeAsync().AsTask().GetAwaiter().GetResult();
            });
            next(app);
        };

        /// <summary>Finds the limiters owned by RateLimitingMiddleware instances in the built pipeline.</summary>
        private static List<IAsyncDisposable> FindRateLimiters(object server)
        {
            var limiters = new List<IAsyncDisposable>();
            if (RateLimitingMiddlewareType is null) return limiters;
            var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
            var pending = new Stack<object>();
            pending.Push(server);
            while (pending.Count > 0 && visited.Count < 20000)
            {
                var current = pending.Pop();
                if (!visited.Add(current)) continue;
                if (current is Delegate callback)
                {
                    foreach (var invocation in callback.GetInvocationList())
                        if (invocation.Target is not null) pending.Push(invocation.Target);
                    continue;
                }
                var type = current.GetType();
                if (type == RateLimitingMiddlewareType)
                {
                    foreach (var field in InstanceFields(type))
                        if (field.GetValue(current) is IAsyncDisposable limiter) limiters.Add(limiter);
                    continue;
                }
                if (current is object?[] items)
                {
                    foreach (var item in items)
                        if (item is not null) pending.Push(item);
                    continue;
                }
                if (!IsPipelineType(type)) continue;
                foreach (var field in InstanceFields(type))
                    if (!field.FieldType.IsValueType && field.GetValue(current) is { } value) pending.Push(value);
            }
            return limiters;
        }

        /// <summary>Internal middleware type; null when a framework upgrade renames it, which turns the walk into a no-op.</summary>
        private static readonly Type? RateLimitingMiddlewareType = typeof(RateLimiterOptions).Assembly
            .GetType("Microsoft.AspNetCore.RateLimiting.RateLimitingMiddleware", throwOnError: false);

        /// <summary>Limits the walk to framework and API pipeline objects, closures and middleware lists.</summary>
        private static bool IsPipelineType(Type type) =>
            type.Namespace?.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) == true ||
            type.Namespace?.StartsWith("Static_X.API", StringComparison.Ordinal) == true ||
            type.IsDefined(typeof(CompilerGeneratedAttribute), false) ||
            type.FullName == "System.Runtime.CompilerServices.Closure" ||
            type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>) &&
            typeof(Delegate).IsAssignableFrom(type.GetGenericArguments()[0]);

        /// <summary>Returns all instance fields declared on the type and its base types.</summary>
        private static IEnumerable<FieldInfo> InstanceFields(Type? type)
        {
            for (; type is not null && type != typeof(object); type = type.BaseType)
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    yield return field;
        }
    }
}
