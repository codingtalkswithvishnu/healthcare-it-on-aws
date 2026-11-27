using System.Text.Json.Nodes;

// Selected exercise invariants only. This is NOT a FHIR specification validator.
static void Require(bool condition, string reason)
{
    if (!condition) throw new InvalidDataException(reason);
}
static string Text(JsonNode? node) => node?.GetValue<string>() ?? "";
static void Inspect(Dictionary<string, JsonObject> resources)
{
    foreach (var (type, resource) in resources)
    {
        Require(Text(resource["resourceType"]) == type, "Unexpected resource type: " + type);
        Require(!string.IsNullOrWhiteSpace(Text(resource["id"])), "Missing logical ID: " + type);
    }
    string patient = "Patient/" + Text(resources["Patient"]["id"]);
    string encounter = "Encounter/" + Text(resources["Encounter"]["id"]);
    foreach (string type in new[] { "Encounter", "Observation", "DiagnosticReport" })
        Require(Text(resources[type]["subject"]?["reference"]) == patient,
            "Subject does not resolve to the exercise Patient: " + type);
    foreach (string type in new[] { "Observation", "DiagnosticReport" })
        Require(Text(resources[type]["encounter"]?["reference"]) == encounter,
            "Encounter reference mismatch: " + type);
    Require(Text(resources["DiagnosticReport"]["result"]?[0]?["reference"]) ==
        "Observation/" + Text(resources["Observation"]["id"]), "Report result mismatch");
}
static Dictionary<string, JsonObject> Copy(Dictionary<string, JsonObject> source) =>
    source.ToDictionary(x => x.Key, x => (JsonObject)x.Value.DeepClone());

try
{
    var resources = new Dictionary<string, JsonObject>();
    foreach (string type in new[] { "Patient", "Encounter", "Observation", "DiagnosticReport" })
    {
        string file = Path.Combine(AppContext.BaseDirectory, type.ToLowerInvariant() + ".json");
        resources[type] = JsonNode.Parse(File.ReadAllText(file))?.AsObject()
            ?? throw new InvalidDataException("Missing object: " + file);
    }
    Inspect(resources);
    Console.WriteLine("PASS four-resource exercise relationships");
    int rejected = 0;
    foreach (string test in new[] { "wrong-patient", "wrong-encounter", "wrong-result", "missing-id" })
    {
        var bad = Copy(resources);
        if (test == "wrong-patient") bad["Observation"]["subject"]!["reference"] = "Patient/wrong";
        if (test == "wrong-encounter") bad["DiagnosticReport"]["encounter"]!["reference"] = "Encounter/wrong";
        if (test == "wrong-result") bad["DiagnosticReport"]["result"]![0]!["reference"] = "Observation/wrong";
        if (test == "missing-id") bad["Patient"].Remove("id");
        try { Inspect(bad); }
        catch (InvalidDataException) { rejected++; Console.WriteLine("PASS rejection: " + test); }
    }
    Require(rejected == 4, "An invalid exercise mutation was accepted");
    foreach (var (type, resource) in resources)
        Console.WriteLine(type + "/" + Text(resource["id"]));
    Console.WriteLine("Illustrations only; [base] requires an approved authenticated server:");
    Console.WriteLine("GET [base]/metadata");
    Console.WriteLine("GET [base]/Patient/cg-1001");
    Console.WriteLine("GET [base]/Observation?patient=cg-1001&_count=10");
    Console.WriteLine("No network calls. No full FHIR/profile validation. 5 exercise checks pass.");
    return 0;
}
catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or InvalidOperationException)
{
    Console.Error.WriteLine("FAIL exercise: " + e.Message);
    return 1;
}
