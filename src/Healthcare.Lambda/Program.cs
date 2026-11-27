using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.EventBridge;
using Amazon.EventBridge.Model;
using Healthcare.Core;

var endpoint = Environment.GetEnvironmentVariable("AWS_LAMBDA_RUNTIME_API")
    ?? throw new InvalidOperationException("This executable is a Lambda custom runtime. Run Healthcare.Checks for local exercises.");
using var http = new HttpClient { BaseAddress = new Uri("http://" + endpoint), Timeout = Timeout.InfiniteTimeSpan };
using var db = new AmazonDynamoDBClient();
using var bus = new AmazonEventBridgeClient();
var app = new Worker(db, bus);
while (true)
{
    using var invocation = await http.GetAsync("/2018-06-01/runtime/invocation/next");
    invocation.EnsureSuccessStatusCode();
    var requestId = invocation.Headers.GetValues("Lambda-Runtime-Aws-Request-Id").Single();
    try
    {
        using var input = JsonDocument.Parse(await invocation.Content.ReadAsStringAsync());
        object result = Environment.GetEnvironmentVariable("MODE") == "publish"
            ? await app.PublishAsync() : await app.ProcessAsync(input.RootElement);
        using var response = await http.PostAsJsonAsync($"/2018-06-01/runtime/invocation/{requestId}/response", result);
        response.EnsureSuccessStatusCode();
    }
    catch (Exception)
    {
        Console.WriteLine("{\"outcome\":\"invocation-failed\"}");
        using var error = await http.PostAsJsonAsync($"/2018-06-01/runtime/invocation/{requestId}/error",
            new { errorMessage = "Learning invocation failed; inspect restricted operational evidence.", errorType = "LearningFailure" });
        error.EnsureSuccessStatusCode();
    }
}

internal sealed class Worker(IAmazonDynamoDB db, IAmazonEventBridge bus)
{
    private readonly string table = Environment.GetEnvironmentVariable("TABLE_NAME")!;
    private readonly string scenario = Environment.GetEnvironmentVariable("SCENARIO")!;
    private static AttributeValue S(string v) => new() { S = v };
    private static AttributeValue N(int v) => new() { N = v.ToString(System.Globalization.CultureInfo.InvariantCulture) };
    private static Dictionary<string, AttributeValue> Key(string value) => new() { ["pk"] = S(value) };
    private async Task<Dictionary<string, AttributeValue>?> ReadAsync(string key)
    {
        var r = await db.GetItemAsync(new GetItemRequest { TableName = table, Key = Key(key), ConsistentRead = true });
        return r.Item is { Count: > 0 } ? r.Item : null;
    }
    public async Task<object> ProcessAsync(JsonElement input)
    {
        var failures = new List<object>();
        foreach (var record in input.GetProperty("Records").EnumerateArray())
        {
            var messageId = record.GetProperty("messageId").GetString()!;
            try
            {
                var e = JsonSerializer.Deserialize<LearningEvent>(record.GetProperty("body").GetString()!, Domain.Json)
                    ?? throw new ArgumentException("empty-event");
                var outcome = await ApplyAsync(e);
                Console.WriteLine(JsonSerializer.Serialize(new { outcome, scenario }));
            }
            catch (Exception x)
            {
                var category = x is ArgumentException or JsonException ? "invalid-contract" : "processing-failure";
                Console.WriteLine(JsonSerializer.Serialize(new { outcome = category, scenario }));
                failures.Add(new { itemIdentifier = messageId });
            }
        }
        return new { batchItemFailures = failures };
    }
    private async Task<string> ApplyAsync(LearningEvent e)
    {
        Domain.Validate(e, scenario);
        var fingerprint = Domain.Fingerprint(e);
        var receiptKey = "receipt#" + e.Source + "#" + e.EventId;
        var seen = await ReadAsync(receiptKey);
        if (seen is not null)
        {
            if (seen["fingerprint"].S != fingerprint) throw new InvalidOperationException("event-id-conflict");
            return "duplicate";
        }
        var stateKey = "state#" + e.RecordId;
        var current = await ReadAsync(stateKey);
        var state = current is null ? null : new RecordState(e.RecordId,
            int.Parse(current["version"].N, System.Globalization.CultureInfo.InvariantCulture), current["status"].S, current["country"].S);
        var decision = Domain.Decide(e, scenario, state);
        if (decision.Outcome == "stale") return "stale";
        var condition = current is null ? "attribute_not_exists(pk)" : "#v = :previous";
        var stateItem = Key(stateKey);
        stateItem["version"] = N(e.Version); stateItem["status"] = S(e.Status); stateItem["country"] = S(e.Country);
        var receiptItem = Key(receiptKey); receiptItem["fingerprint"] = S(fingerprint);
        var outboxItem = Key("outbox#" + e.EventId);
        outboxItem["kind"] = S("outbox"); outboxItem["payload"] = S(JsonSerializer.Serialize(e, Domain.Json));
        var putState = new Put { TableName = table, Item = stateItem, ConditionExpression = condition };
        if (current is not null)
        {
            putState.ExpressionAttributeNames = new() { ["#v"] = "version" };
            putState.ExpressionAttributeValues = new() { [":previous"] = N(state!.Version) };
        }
        try
        {
            await db.TransactWriteItemsAsync(new TransactWriteItemsRequest
            {
                TransactItems = [
                    new() { Put = putState },
                    new() { Put = new Put { TableName = table, Item = receiptItem, ConditionExpression = "attribute_not_exists(pk)" } },
                    new() { Put = new Put { TableName = table, Item = outboxItem, ConditionExpression = "attribute_not_exists(pk)" } }
                ]
            });
            return "applied";
        }
        catch (TransactionCanceledException)
        {
            // A concurrent accepted copy is success; all other conflicts remain retryable failures.
            seen = await ReadAsync(receiptKey);
            if (seen is not null && seen["fingerprint"].S == fingerprint) return "duplicate";
            throw;
        }
    }
    public async Task<object> PublishAsync()
    {
        // Deliberately bounded learning scan; production should use an indexed or stream-based relay.
        var published = 0;
        Dictionary<string, AttributeValue>? cursor = null;
        for (var page = 0; page < 10; page++)
        {
            var result = await db.ScanAsync(new ScanRequest
            {
                TableName = table, Limit = 100, ExclusiveStartKey = cursor,
                FilterExpression = "#k = :outbox", ExpressionAttributeNames = new() { ["#k"] = "kind" },
                ExpressionAttributeValues = new() { [":outbox"] = S("outbox") }
            });
            foreach (var item in result.Items ?? [])
            {
                var sent = await bus.PutEventsAsync(new PutEventsRequest { Entries = [new()
                {
                    EventBusName = Environment.GetEnvironmentVariable("BUS_NAME"),
                    Source = "learning." + scenario, DetailType = "LearningRecordChanged",
                    Detail = item["payload"].S
                }] });
                if (sent.FailedEntryCount != 0) throw new IOException("eventbridge-entry-failed");
                await db.DeleteItemAsync(new DeleteItemRequest { TableName = table, Key = Key(item["pk"].S) });
                published++;
            }
            cursor = result.LastEvaluatedKey;
            if (cursor is null || cursor.Count == 0) break;
        }
        Console.WriteLine(JsonSerializer.Serialize(new { outcome = "published", count = published, scenario }));
        return new { published };
    }
}
