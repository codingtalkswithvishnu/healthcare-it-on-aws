using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Healthcare.Core;

public sealed record LearningEvent(string EventId, string Source, string Scenario,
    string RecordId, int Version, string Status, string OccurredAt, string Country);
public sealed record RecordState(string RecordId, int Version, string Status, string Country);
public sealed record Decision(string Outcome, RecordState? State);

public static class Domain
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { PropertyNameCaseInsensitive = false, UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };
    private static readonly Dictionary<string, string[]> States = new()
    {
        ["patient"] = ["booked", "arrived", "cancelled"],
        ["provider"] = ["preliminary", "final", "corrected"],
        ["payer"] = ["submitted", "acknowledged", "decision-recorded"],
        ["pharma"] = ["received", "needs-information", "ready-for-review"],
        ["medtech"] = ["observed", "available", "maintenance"]
    };
    private static readonly Dictionary<string, string[]> Transitions = new()
    {
        ["patient:booked"] = ["arrived", "cancelled"],
        ["provider:preliminary"] = ["final"],
        ["provider:final"] = ["corrected"],
        ["provider:corrected"] = ["corrected"],
        ["payer:submitted"] = ["acknowledged"],
        ["payer:acknowledged"] = ["decision-recorded"],
        ["pharma:received"] = ["needs-information", "ready-for-review"],
        ["pharma:needs-information"] = ["ready-for-review"],
        ["medtech:observed"] = ["available", "maintenance"],
        ["medtech:available"] = ["maintenance"],
        ["medtech:maintenance"] = ["available"]
    };
    public static string[] Scenarios => States.Keys.ToArray();
    public static string InitialStatus(string scenario) => States[scenario][0];
    public static void Validate(LearningEvent e, string scenario)
    {
        if (!States.ContainsKey(scenario) || e.Scenario != scenario || e.Source != "learning." + scenario)
            throw new ArgumentException("source-or-scenario");
        if (e.Country is not ("US" or "IN")) throw new ArgumentException("country");
        if (e.Version < 1 || !States[scenario].Contains(e.Status)) throw new ArgumentException("version-or-status");
        foreach (var id in new[] { e.EventId, e.RecordId })
            if (id is null || !Regex.IsMatch(id, "^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$"))
                throw new ArgumentException("identifier");
        if (e.OccurredAt is null || !Regex.IsMatch(e.OccurredAt, @"(Z|[+-]\d{2}:\d{2})$") ||
            !DateTimeOffset.TryParse(e.OccurredAt, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out _)) throw new ArgumentException("timestamp-offset");
    }
    public static string Fingerprint(LearningEvent e) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(e, Json))));
    public static Decision Decide(LearningEvent e, string scenario, RecordState? current)
    {
        Validate(e, scenario);
        if (current is null)
        {
            if (e.Version != 1 || e.Status != InitialStatus(scenario))
                throw new InvalidOperationException("initial-state-required");
        }
        else
        {
            if (e.Country != current.Country) throw new InvalidOperationException("country-change");
            if (e.Version <= current.Version)
            {
                if (e.Version == current.Version && e.Status != current.Status)
                    throw new InvalidOperationException("same-version-conflict");
                return new("stale", current);
            }
            if (e.Version != current.Version + 1) throw new InvalidOperationException("version-gap");
            if (!Transitions.TryGetValue(scenario + ":" + current.Status, out var next) || !next.Contains(e.Status))
                throw new InvalidOperationException("transition");
        }
        return new("applied", new(e.RecordId, e.Version, e.Status, e.Country));
    }
}

// Process-local transaction model for learning and behavior tests, not production persistence.
public sealed class MemoryStore
{
    private readonly object gate = new();
    private readonly Dictionary<string, RecordState> records = new();
    private readonly Dictionary<string, string> receipts = new();
    private readonly Dictionary<string, LearningEvent> outbox = new();
    public int OutboxCount { get { lock (gate) return outbox.Count; } }
    public RecordState? Get(string scenario, string id)
    { lock (gate) return records.GetValueOrDefault(scenario + ":" + id); }
    public string Apply(LearningEvent e, bool simulateFailure = false)
    {
        lock (gate)
        {
            Domain.Validate(e, e.Scenario);
            var receipt = e.Source + ":" + e.EventId;
            var fingerprint = Domain.Fingerprint(e);
            if (receipts.TryGetValue(receipt, out var seen))
            {
                if (seen != fingerprint) throw new InvalidOperationException("event-id-conflict");
                return "duplicate";
            }
            var key = e.Scenario + ":" + e.RecordId;
            var decision = Domain.Decide(e, e.Scenario, records.GetValueOrDefault(key));
            if (decision.Outcome == "stale") return "stale";
            if (simulateFailure) throw new IOException("simulated-before-commit");
            records[key] = decision.State!;
            receipts[receipt] = fingerprint;
            outbox[receipt] = e;
            return "applied";
        }
    }
}
