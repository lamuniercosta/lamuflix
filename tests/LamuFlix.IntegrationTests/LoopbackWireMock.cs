using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;
using WireMock.Settings;

namespace LamuFlix.IntegrationTests;

/// <summary>
/// Starts WireMock stubs on the loopback interface. A bare <c>WireMockServer.Start()</c> binds a wildcard
/// prefix (all interfaces), which makes Windows Firewall raise its public/private network prompt for the test host.
/// </summary>
public static class LoopbackWireMock
{
    private static readonly string FixtureRoot = ResolveFixtureRoot();

    private static readonly Dictionary<string, string[]> CredentialQueryParameters =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["omdb"] = ["apikey"],
            ["tmdb"] = ["api_key"],
            ["opensubtitles"] = [],
            ["ollama"] = [],
        };

    private static readonly string[] SupportedFields =
        ["method", "path", "urlPath", "query", "status", "headers", "jsonBody", "bodyFileName"];

    public static WireMockServer Start() => WireMockServer.Start(new WireMockServerSettings
    {
        Urls = ["http://127.0.0.1:0"],
    });

    public static WireMockServer StartHttps() => WireMockServer.Start(new WireMockServerSettings
    {
        Urls = ["https://127.0.0.1:0"],
    });

    public static string Body(string service, string name, params (string Token, string Value)[] replacements)
    {
        var path = Path.Combine(MappingFolder(service, null, "bodies"), string.Concat(name, ".json"));
        return ApplyReplacements(File.ReadAllText(path), path, replacements);
    }

    public static IReadOnlyList<SharedMapping> ReadMappings(
        string service,
        string? fixtureRoot = null,
        params (string Token, string Value)[] replacements)
    {
        var mappings = new List<SharedMapping>();
        foreach (var file in Directory.GetFiles(MappingFolder(service, fixtureRoot, "mappings"), "*.json").Order())
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            mappings.Add(ParseMapping(document.RootElement, file, service, fixtureRoot, replacements));
        }

        return mappings;
    }

    public static void ApplyMappings(
        WireMockServer server,
        string service,
        params (string Token, string Value)[] replacements)
    {
        foreach (var mapping in ReadMappings(service, null, replacements))
        {
            var request = Request.Create().WithPath(mapping.Path).UsingMethod(mapping.Method);
            foreach (var (name, value) in mapping.Query)
            {
                request = request.WithParam(name, value);
            }

            var response = Response.Create().WithStatusCode(mapping.Status).WithBody(mapping.Content);
            foreach (var (name, value) in mapping.Headers)
            {
                response = response.WithHeader(name, value);
            }

            server.Given(request).RespondWith(response);
        }
    }

    private static SharedMapping ParseMapping(
        JsonElement element,
        string file,
        string service,
        string? fixtureRoot,
        (string Token, string Value)[] replacements)
    {
        ValidateFields(element, file);
        var method = RequiredString(element, "method", file);
        var hasPath = element.TryGetProperty("path", out var pathValue);
        var hasUrlPath = element.TryGetProperty("urlPath", out var urlPathValue);
        if (hasPath == hasUrlPath)
        {
            throw new InvalidOperationException(
                string.Concat("Mapping must have exactly one of path and urlPath: ", file));
        }

        var path = hasPath
            ? ReadString(pathValue, "path", file)
            : ReadString(urlPathValue, "urlPath", file);
        var status = element.TryGetProperty("status", out var statusValue) && statusValue.TryGetInt32(out var code)
            ? code
            : throw new InvalidOperationException(string.Concat("Mapping has no numeric status: ", file));
        var body = ReadBody(element, file, service, fixtureRoot, replacements);
        return new SharedMapping(method, path, ReadQuery(element, file, service), status, ReadHeaders(element, file), body);
    }

    private static void ValidateFields(JsonElement element, string file)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (!SupportedFields.Contains(property.Name, StringComparer.Ordinal))
            {
                throw new InvalidOperationException(
                    string.Concat("Unsupported mapping field '", property.Name, "' in ", file));
            }
        }
    }

    private static string ReadBody(
        JsonElement element,
        string file,
        string service,
        string? fixtureRoot,
        (string Token, string Value)[] replacements)
    {
        if (element.TryGetProperty("jsonBody", out var inline))
        {
            return inline.ValueKind == JsonValueKind.Object || inline.ValueKind == JsonValueKind.Array
                ? inline.GetRawText()
                : throw new InvalidOperationException(string.Concat("jsonBody must be JSON in ", file));
        }

        if (!element.TryGetProperty("bodyFileName", out var nameValue))
        {
            throw new InvalidOperationException(string.Concat("Mapping has no bodyFileName or jsonBody: ", file));
        }

        var name = ReadString(nameValue, "bodyFileName", file);
        if (Path.IsPathRooted(name) || name.Contains("..", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(string.Concat("Invalid bodyFileName in ", file));
        }

        var path = Path.Combine(MappingFolder(service, fixtureRoot: fixtureRoot), name);
        return ApplyReplacements(File.ReadAllText(path), path, replacements);
    }

    private static string ApplyReplacements(
        string body,
        string path,
        (string Token, string Value)[] replacements)
    {
        foreach (var (token, value) in replacements)
        {
            body = body.Replace(string.Concat("{{", token, "}}"), value, StringComparison.Ordinal);
        }

        if (body.Contains("{{", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(string.Concat("Unresolved body token in ", path));
        }

        return body;
    }

    private static IReadOnlyDictionary<string, string> ReadQuery(JsonElement element, string file, string service)
    {
        var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!element.TryGetProperty("query", out var value))
        {
            return query;
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException(string.Concat("query must be an object in ", file));
        }

        var excluded = CredentialQueryParameters.TryGetValue(service, out var parameters)
            ? parameters
            : [];
        foreach (var property in value.EnumerateObject())
        {
            if (excluded.Contains(property.Name, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (property.Value.ValueKind != JsonValueKind.String || property.Value.GetString() is not { } text)
            {
                throw new InvalidOperationException(
                    string.Concat("Unsupported query matcher on '", property.Name, "' in ", file));
            }

            query[property.Name] = text;
        }

        return query;
    }

    private static IReadOnlyDictionary<string, string> ReadHeaders(JsonElement element, string file)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!element.TryGetProperty("headers", out var value))
        {
            return headers;
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException(string.Concat("headers must be an object in ", file));
        }

        foreach (var property in value.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.String || property.Value.GetString() is not { } text)
            {
                throw new InvalidOperationException(
                    string.Concat("Unsupported header value on '", property.Name, "' in ", file));
            }

            headers[property.Name] = text;
        }

        return headers;
    }

    private static string RequiredString(JsonElement element, string name, string file) =>
        element.TryGetProperty(name, out var value)
            ? ReadString(value, name, file)
            : throw new InvalidOperationException(string.Concat("Mapping has no ", name, ": ", file));

    private static string ReadString(JsonElement value, string name, string file) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { } text
            ? text
            : throw new InvalidOperationException(string.Concat(name, " must be a string in ", file));

    private static string MappingFolder(string service, string? fixtureRoot, params string[] segments) =>
        Path.Combine([fixtureRoot ?? FixtureRoot, service, .. segments]);

    private static string ResolveFixtureRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "tests", "fakes");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            string.Concat("tests/fakes was not found above ", AppContext.BaseDirectory));
    }

    public sealed record SharedMapping(
        string Method,
        string Path,
        IReadOnlyDictionary<string, string> Query,
        int Status,
        IReadOnlyDictionary<string, string> Headers,
        string Content);
}
