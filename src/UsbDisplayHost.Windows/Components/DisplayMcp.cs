using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace UsbDisplayHost.Windows.Components;

public static class DisplayMcp
{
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
                        inputSchema = new { type = "object", properties = new { channel = new { type = "string" },
                            observedAt = new { type = "string" }, ttlSeconds = new { type = "integer" } },
                            required = new[] { "channel", "observedAt", "ttlSeconds" }, additionalProperties = true } } } };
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
