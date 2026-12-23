// Calls every public async method of the library against a fake server and matches the recorded requests with the
// operations in the OJS OpenAPI document. Nothing goes over the network.
// Usage: dotnet run --project tools/api-check/coverage -- swagger-source.json
using System.Collections;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OJS3_5.Library;

if (args.Length != 1) { Console.Error.WriteLine("Usage: Coverage <swagger-source.json>"); return 2; }

const int Variants = 12;   // each method is called with different enum values, Booleans and missing optional values
var specFile = Path.GetFullPath(args[0]);
var operations = ReadSpec(specFile);
var server = new FakeServer();
var ojs = new OjsClient(new HttpClient(server), new OjsClientOptions { BaseUrl = "https://ojs.test", JournalPath = "journal", ApiToken = "token" });
var silent = new List<string>();
await CallAll(ojs, "ojs");

var requests = server.Requests.Distinct().ToList();
var covered = requests.Select(Match).OfType<Operation>().ToHashSet();
var missing = operations.Where(o => !covered.Contains(o)).ToList();
Console.WriteLine($"Operations in the document: {operations.Count}");
Console.WriteLine($"Covered by the library:     {covered.Count}");
Console.WriteLine($"Not covered:                {missing.Count}");
foreach (var o in missing) Console.WriteLine($"  {o.Method} {o.Path}");

var unknown = requests.Where(r => Match(r) is null).ToList();
if (unknown.Count > 0) Console.WriteLine("Requests that are not in the document:");
foreach (var r in unknown) Console.WriteLine($"  {r.Method} {r.Path}");
if (silent.Count > 0) Console.WriteLine("Methods that sent no request (check these by hand):");
foreach (var s in silent) Console.WriteLine($"  {s}");

// The documented claim: only paths with a segment that starts with "_" are left out.
var claimHolds = silent.Count == 0 && missing.All(o => o.Path.Contains("/_"));
Console.WriteLine(claimHolds ? "OK: only paths with a segment that starts with _ are not covered." : "FAILED: see above.");
return claimHolds ? 0 : 1;

// Credits a request to one operation only: the one with the fewest placeholders, then the one whose placeholder types
// fit best (so /invitations/1 is {invitationId}, and /invitations/x is {type}). Types only break ties, because the
// document gets some wrong: it calls the {key} of /emailTemplates/{key} an integer.
Operation? Match(Request r) => operations.Where(o => o.Method == r.Method && o.Pattern.IsMatch(r.Path))
    .OrderBy(o => o.Integers.Count + o.Strings.Count)
    .ThenBy(o => o.Integers.Count(i => !int.TryParse(r.Path.Split('/')[i], out _)))
    .ThenByDescending(o => o.Integers.Count).FirstOrDefault();

static List<Operation> ReadSpec(string file)
{
    using var document = JsonDocument.Parse(File.ReadAllText(file));
    var result = new List<Operation>();
    foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject())
        foreach (var verb in path.Value.EnumerateObject().Where(v => v.Name is "get" or "put" or "post" or "delete" or "patch"))
        {
            var integers = new HashSet<string>();
            foreach (var owner in new[] { path.Value, verb.Value })
                if (owner.TryGetProperty("parameters", out var parameters))
                    foreach (var p in parameters.EnumerateArray())
                        if (p.TryGetProperty("in", out var place) && place.GetString() == "path" && TypeOf(p) == "integer")
                            integers.Add(p.GetProperty("name").GetString()!);
            var segments = path.Name.Trim('/').Split('/');
            var pattern = string.Join("/", segments.Select(s => s.StartsWith('{') ? "[^/]+" : Regex.Escape(s)));
            var placeholders = Enumerable.Range(0, segments.Length).Where(i => segments[i].StartsWith('{'))
                .ToLookup(i => integers.Contains(segments[i].Trim('{', '}')));
            result.Add(new Operation(verb.Name.ToUpperInvariant(), path.Name, new Regex($"^{pattern}$"), [.. placeholders[true]], [.. placeholders[false]]));
        }
    return result;

    static string? TypeOf(JsonElement p) =>
        p.TryGetProperty("type", out var t) || (p.TryGetProperty("schema", out var s) && s.TryGetProperty("type", out t)) ? t.GetString() : null;
}

async Task CallAll(object resource, string name)
{
    var methods = resource.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Where(m => m.Name.EndsWith("Async") && m.Name is not ("SendAsync" or "DisposeAsync") && !m.IsGenericMethod);
    foreach (var method in methods)
    {
        var before = server.Requests.Count;
        var error = "";
        for (var variant = 0; variant < Variants; variant++)
        {
            try
            {
                var result = method.Invoke(resource, method.GetParameters().Select(p => Value(p.ParameterType, p.Name!, variant)).ToArray());
                if (result is Task task) await task.WaitAsync(TimeSpan.FromSeconds(5));
                else if (result is not null) await ((dynamic)result).GetAsyncEnumerator(default(CancellationToken)).MoveNextAsync();
            }
            catch (Exception ex) { error = (ex.InnerException ?? ex).Message.Split('\n')[0]; }   // the canned answer does not fit every method
        }
        if (server.Requests.Count == before) silent.Add($"{name}.{method.Name}: {error}");
    }
    foreach (var property in resource.GetType().GetProperties().Where(p => p.PropertyType.Namespace == "OJS3_5.Library.Resources"))
        await CallAll(property.GetValue(resource)!, $"{name}.{property.Name}");
}

// Makes up a value for a parameter or model property.
object? Value(Type type, string name, int variant)
{
    if (Nullable.GetUnderlyingType(type) is { } underlying) return variant % 2 == 0 ? Value(underlying, name, variant) : null;
    if (type == typeof(string))
        return name.Contains("contentType", StringComparison.OrdinalIgnoreCase) || name.Contains("mime", StringComparison.OrdinalIgnoreCase) ? "text/plain"
            : name.Contains("path", StringComparison.OrdinalIgnoreCase) ? specFile   // uploads need a file that exists
            : "x";
    if (type == typeof(int)) return 1;
    if (type == typeof(bool)) return variant % 2 == 0;
    if (type == typeof(Uri)) return new Uri("https://example.com");
    if (type == typeof(Stream)) return new MemoryStream([1]);
    if (type.IsEnum) { var values = Enum.GetValues(type); return values.GetValue(variant % values.Length); }
    if (type.IsValueType) return Activator.CreateInstance(type);
    if (type.IsArray || (type.IsGenericType && type.IsInterface && typeof(IEnumerable).IsAssignableFrom(type)))
    {
        var element = type.IsArray ? type.GetElementType()! : type.GetGenericArguments()[0];
        var array = Array.CreateInstance(element, 1);
        array.SetValue(Value(element, name, variant), 0);
        return array;
    }
    if (type.GetConstructor(Type.EmptyTypes) is null) return null;
    var model = Activator.CreateInstance(type)!;
    foreach (var p in type.GetProperties().Where(p => p.CanWrite && p.GetIndexParameters().Length == 0))
    {
        if (p.PropertyType == typeof(string)) p.SetValue(model, "x");
        else if (p.PropertyType == typeof(int) || p.PropertyType == typeof(int?)) p.SetValue(model, 1);
    }
    return model;
}

// Integers and Strings hold the positions of the placeholders in the path.
record Operation(string Method, string Path, Regex Pattern, List<int> Integers, List<int> Strings);
record Request(string Method, string Path);

class FakeServer : HttpMessageHandler
{
    public List<Request> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        Requests.Add(new Request(request.Method.Method, Uri.UnescapeDataString(path[(path.IndexOf("/api/v1/") + 8)..])));
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"id":1,"urlPath":"journal","itemsMax":0,"items":[]}""", Encoding.UTF8, "application/json")
        });
    }
}
