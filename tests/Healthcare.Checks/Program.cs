using Healthcare.Core;
using System.Text.Json;

var checks = 0;
void Check(bool condition, string name)
{ if (!condition) throw new Exception("FAIL: " + name); checks++; Console.WriteLine("PASS " + name); }
void Reject(Action action, string name)
{
    try { action(); } catch (Exception x) when (x is ArgumentException or InvalidOperationException or IOException or JsonException)
    { checks++; Console.WriteLine("PASS " + name); return; }
    throw new Exception("FAIL expected rejection: " + name);
}
LearningEvent Event(string scenario, string status, string id = "e1", int v = 1) =>
    new(id, "learning." + scenario, scenario, "DEMO-001", v, status, "2026-11-28T09:00:00Z", "IN");
foreach (var scenario in Domain.Scenarios)
{
    var store = new MemoryStore();
    var first = Event(scenario, Domain.InitialStatus(scenario));
    Check(store.Apply(first) == "applied", scenario + " initial");
    Check(store.Apply(first) == "duplicate", scenario + " duplicate");
    Check(store.OutboxCount == 1, scenario + " one outbox entry");
    Reject(() => store.Apply(first with { Country = "US" }), scenario + " reused event ID conflict");
}
var m = new MemoryStore(); var p = Event("provider", "preliminary");
m.Apply(p);
Check(m.Apply(p with { EventId = "e2", Version = 2, Status = "final" }) == "applied", "final result");
Check(m.Apply(p with { EventId = "e3", Version = 3, Status = "corrected" }) == "applied", "correction");
Check(m.Apply(p with { EventId = "late" }) == "stale", "late version does not overwrite");
Check(m.Get("provider", "DEMO-001")!.Status == "corrected", "correction retained");
Reject(() => m.Apply(p with { EventId = "conflict", Version = 3, Status = "final" }), "same version conflict");
Reject(() => m.Apply(p with { EventId = "gap", Version = 5, Status = "corrected" }), "missing version");
Reject(() => m.Apply(p with { EventId = "bad", Version = 4, Status = "preliminary" }), "invalid transition");
var atomic = new MemoryStore();
Reject(() => atomic.Apply(p, simulateFailure: true), "precommit failure");
Check(atomic.Get("provider", "DEMO-001") is null && atomic.OutboxCount == 0, "no partial commit");
Check(atomic.Apply(p) == "applied", "retry after precommit failure");
Reject(() => Domain.Validate(p with { OccurredAt = "2026-11-28T09:00:00" }, "provider"), "timezone required");
Reject(() => Domain.Validate(p with { RecordId = "../patient" }, "provider"), "bounded identifiers");
Reject(() => Domain.Validate(p, "payer"), "scenario isolation");
Reject(() => JsonSerializer.Deserialize<LearningEvent>("{\"unexpected\":1}", Domain.Json), "unexpected fields");
var concurrent = new MemoryStore();
var results = new System.Collections.Concurrent.ConcurrentBag<string>();
Parallel.For(0, 20, _ => results.Add(concurrent.Apply(p)));
Check(results.Count(x => x == "applied") == 1 && concurrent.OutboxCount == 1, "concurrent local duplicates");
Console.WriteLine($"Completed {checks} behavior checks. Local model only; AWS transaction execution is separate.");
