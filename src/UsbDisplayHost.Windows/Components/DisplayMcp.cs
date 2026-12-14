using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace UsbDisplayHost.Windows.Components;

public static class DisplayMcp
{
    private static readonly JsonElement PublishSchema = JsonSerializer.Deserialize<JsonElement>("""
        {
          "type":"object",
          "required":["channel","observedAt","ttlSeconds"],
          "properties":{
            "channel":{"enum":["quota.snapshot","agent.status","tasks.today","weather.now","sensor.temp","social.followers","video.views","build.progress","custom.text"]},
            "observedAt":{"type":"string","format":"date-time"},
            "ttlSeconds":{"type":"integer","minimum":1,"maximum":86400},
            "disconnected":{"type":"boolean","description":"断开时仅提交公共字段和完整绑定标识"},
            "account":{"$ref":"#/$defs/alias"},"model":{"$ref":"#/$defs/alias"},"objectId":{"$ref":"#/$defs/alias"},
            "platform":{"$ref":"#/$defs/alias"},
            "windows":{"type":"array","maxItems":12,"items":{
              "type":"object","required":["period"],"oneOf":[{"required":["remainingPct"],"not":{"required":["limit"]}},{"required":["remaining"],"not":{"required":["remainingPct"]}}],
              "properties":{"period":{"$ref":"#/$defs/alias"},"remainingPct":{"type":"number","minimum":0,"maximum":100},
                "remaining":{"$ref":"#/$defs/count"},"limit":{"type":"integer","minimum":1},"resetAt":{"type":"string","format":"date-time"}},
              "additionalProperties":false}},
            "today":{"type":"object","required":["date"],"anyOf":[{"required":["tokens"]},{"required":["requests"]},{"required":["cost"]}],
              "properties":{"date":{"type":"string","format":"date"},"tokens":{"$ref":"#/$defs/count"},"requests":{"$ref":"#/$defs/count"},
                "cost":{"type":"number","minimum":0}},"additionalProperties":false},
            "balance":{"type":"number","minimum":0},"currency":{"type":"string","pattern":"^[A-Z]{3}$"},
            "tool":{"$ref":"#/$defs/text"},"summary":{"$ref":"#/$defs/text"},"status":{"$ref":"#/$defs/text"},
            "items":{"type":"array","maxItems":64,"items":{"type":"object","required":["id","title","done"],
              "properties":{"id":{"$ref":"#/$defs/text"},"title":{"$ref":"#/$defs/text"},"done":{"type":"boolean"},
                "dueAt":{"type":"string","format":"date-time"}},"additionalProperties":false}},
            "city":{"$ref":"#/$defs/text"},"condition":{"$ref":"#/$defs/text"},"temperature":{"type":"number"},
            "unit":{"$ref":"#/$defs/text"},"sensor":{"$ref":"#/$defs/text"},
            "followers":{"$ref":"#/$defs/count"},"views":{"$ref":"#/$defs/count"},
            "project":{"$ref":"#/$defs/text"},"stage":{"$ref":"#/$defs/text"},"progress":{"type":"number","minimum":0,"maximum":100},
            "text":{"$ref":"#/$defs/text"}
          },
          "$defs":{
            "alias":{"type":"string","minLength":1,"maxLength":64,"pattern":"^[\\p{L}\\p{Nd}._-]+$"},
            "count":{"type":"integer","minimum":0},
            "text":{"type":"string","minLength":1,"maxLength":120,"pattern":"^(?=.*\\S)[^\\u0000-\\u001F\\u007F-\\u009F]+$"}
          },
          "allOf":[
            {"if":{"properties":{"channel":{"const":"quota.snapshot"}}},"then":{"required":["account"]}},
            {"if":{"properties":{"channel":{"enum":["social.followers","video.views"]}}},"then":{"required":["account","platform"]}},
            {"if":{"properties":{"channel":{"const":"video.views"}}},"then":{"required":["objectId"]}},
            {"if":{"anyOf":[{"required":["balance"]},{"required":["today"],"properties":{"today":{"required":["cost"]}}}]},"then":{"required":["currency"]}}
          ],
          "anyOf":[
            {"required":["disconnected"],"properties":{"disconnected":{"const":true}}},
            {"properties":{"channel":{"const":"quota.snapshot"}},"anyOf":[{"required":["windows"],"properties":{"windows":{"minItems":1}}},{"required":["balance"]},{"required":["today"]}]},
            {"properties":{"channel":{"const":"agent.status"}},"required":["tool","summary","status"]},
            {"properties":{"channel":{"const":"tasks.today"}},"required":["items"]},
            {"properties":{"channel":{"const":"weather.now"}},"required":["city","condition","temperature","unit"]},
            {"properties":{"channel":{"const":"sensor.temp"}},"required":["sensor","temperature","unit"]},
            {"properties":{"channel":{"const":"social.followers"}},"required":["followers"]},
            {"properties":{"channel":{"const":"video.views"}},"required":["views"]},
            {"properties":{"channel":{"const":"build.progress"}},"required":["project","stage","status"]},
            {"properties":{"channel":{"const":"custom.text"}},"required":["text"]}
          ],
          "additionalProperties":false
        }
        """);

    public static async Task<int> RunAsync()
    {
        var token = Environment.GetEnvironmentVariable("USB_DISPLAY_PUBLISH_TOKEN");
        if (token is not { Length: 64 } || !token.All(char.IsAsciiHexDigit)) { return 1; }
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
            { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var input = new BufferedStream(Console.OpenStandardInput());
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        var buffer = new byte[LocalDisplayBridge.MaximumBytes];
        int count = 0;
        bool ready = false;
        while (input.ReadByte() is int next && next >= 0)
        {
            if (next != 10)
            {
                if (count >= buffer.Length) { return 1; }
                buffer[count++] = (byte)next;
                continue;
            }
            if (count == 0) { continue; }
            object? id = null;
            try
            {
                using var document = JsonDocument.Parse(buffer.AsMemory(0, count),
                    new JsonDocumentOptions { MaxDepth = 12, AllowDuplicateProperties = false });
                var rpc = document.RootElement;
                if (rpc.GetProperty("jsonrpc").GetString() != "2.0") { throw new JsonException(); }
                string? method = rpc.GetProperty("method").GetString();
                if (!rpc.TryGetProperty("id", out var requestId)) { continue; }
                if (requestId.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)) { throw new JsonException(); }
                id = requestId.Clone();
                object result;
                if (method == "initialize")
                {
                    ready = true;
                    result = new { protocolVersion = "2025-06-18", capabilities = new { tools = new { } },
                        serverInfo = new { name = "display", version = "1.0.0" } };
                }
                else if (method == "ping") { result = new { }; }
                else if (ready && method == "tools/list")
                {
                    result = new { tools = new[] { new { name = "display.publish", description = "向已授权的本机通道提交展示快照",
                        inputSchema = PublishSchema } } };
                }
                else if (ready && method == "tools/call" && rpc.GetProperty("params").GetProperty("name").GetString() == "display.publish")
                {
                    var payload = rpc.GetProperty("params").GetProperty("arguments");
                    using var body = new StringContent(payload.GetRawText(), Encoding.UTF8, "application/json");
                    bool accepted;
                    try
                    {
                        using var response = await client.PostAsync(LocalDisplayBridge.Endpoint, body).ConfigureAwait(false);
                        accepted = response.StatusCode == System.Net.HttpStatusCode.NoContent;
                    }
                    catch (Exception error) when (error is HttpRequestException or TaskCanceledException) { accepted = false; }
                    result = new { isError = !accepted, content = new[] { new { type = "text", text = accepted ? "本机已接收" : "未接收，请核实授权与事件字段" } } };
                }
                else
                {
                    output.WriteLine(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, error = new { code = -32601, message = "方法不可用" } }));
                    continue;
                }
                output.WriteLine(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, result }));
            }
            catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
            { output.WriteLine(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, error = new { code = -32600, message = "请求无效" } })); }
            finally { count = 0; }
        }
        return 0;
    }
}
