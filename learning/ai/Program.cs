using System.Text.Json.Nodes;

// Response-contract checks only: NOT truth assessment, PHI detection, or model evaluation.
static void Check(JsonObject draft, HashSet<string> known)
{
    if (draft["status"]?.GetValue<string>() != "draft")
        throw new InvalidDataException("Only a draft is accepted");
    if (draft["requiresHumanReview"]?.GetValue<bool>() != true)
        throw new InvalidDataException("Review requirement missing");
    if (string.IsNullOrWhiteSpace(draft["summary"]?.GetValue<string>()))
        throw new InvalidDataException("Summary missing");
    if (draft["evidenceIds"] is not JsonArray ids || ids.Count == 0)
        throw new InvalidDataException("Evidence IDs missing");
    foreach (var id in ids)
        if (id is null || !known.Contains(id.GetValue<string>()))
            throw new InvalidDataException("Unknown evidence ID");
    if (draft["unresolved"] is not JsonArray unresolved ||
        unresolved.Any(x => x is null || string.IsNullOrWhiteSpace(x.GetValue<string>())))
        throw new InvalidDataException("Explicit unresolved-items array required");
}
try
{
    string folder = AppContext.BaseDirectory;
    var evidence = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "evidence.json")))!.AsArray();
    var known = evidence.Select(x => x!["id"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
    var draft = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "candidate.json")))!.AsObject();
    Check(draft, known);
    Console.WriteLine("PASS reference response contract");
    int rejections = 0;
    foreach (string test in new[] { "unknown-evidence", "missing-review", "unsupported-status", "missing-unresolved", "empty-summary" })
    {
        var bad = (JsonObject)draft.DeepClone();
        if (test == "unknown-evidence") bad["evidenceIds"] = new JsonArray("E999");
        if (test == "missing-review") bad.Remove("requiresHumanReview");
        if (test == "unsupported-status") bad["status"] = "approved";
        if (test == "missing-unresolved") bad.Remove("unresolved");
        if (test == "empty-summary") bad["summary"] = " ";
        try { Check(bad, known); }
        catch (InvalidDataException) { rejections++; Console.WriteLine("PASS rejection: " + test); }
    }
    if (rejections != 5) throw new InvalidDataException("Invalid candidate accepted");
    var unsupported = (JsonObject)draft.DeepClone();
    unsupported["summary"] = "The payer approved the case.";
    Check(unsupported, known);
    Console.WriteLine("LIMIT: a false summary with valid IDs can pass mechanical checks.");
    Console.WriteLine("Compare every assertion with its evidence. Human review remains required.");
    Console.WriteLine("No model calls. No cloud resources. 6 response-contract checks pass.");
    return 0;
}
catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or InvalidOperationException)
{
    Console.Error.WriteLine("FAIL exercise: " + e.Message);
    return 1;
}
