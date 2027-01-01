using System;
using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

static class Obs
{
    static readonly string Config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "obs-studio", "plugin_config", "obs-websocket", "config.json");

    public static async Task RunSkeleton(string? name, string? color)
    {
        try
        {
            var config = JsonNode.Parse(await File.ReadAllTextAsync(Config))!;
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            using var ws = new ClientWebSocket();
            await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{(int?)config["server_port"] ?? 4455}"), cts.Token);

            var hello = (await Receive(ws, cts.Token))["d"]!;
            var identify = new JsonObject { ["rpcVersion"] = 1, ["eventSubscriptions"] = 0 };
            if (hello["authentication"] is JsonNode auth)
                identify["authentication"] = Hash(Hash((string?)config["server_password"] + auth["salt"]) + auth["challenge"]);
            await Send(ws, 1, identify, cts.Token);
            await Receive(ws, cts.Token);

            await Send(ws, 6, new JsonObject
            {
                ["requestType"] = "CallVendorRequest",
                ["requestId"] = "skeleton",
                ["requestData"] = new JsonObject
                {
                    ["vendorName"] = "obs-browser",
                    ["requestType"] = "emit_event",
                    ["requestData"] = new JsonObject { ["event_name"] = "skeleton", ["event_data"] = new JsonObject { ["name"] = name, ["color"] = color } },
                },
            }, cts.Token);
            var status = (await Receive(ws, cts.Token))["d"]!["requestStatus"]!;
            if (!(bool)status["result"]!) throw new Exception((string?)status["comment"] ?? $"error {status["code"]}");
            await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, cts.Token);
        }
        catch (Exception e) { Console.WriteLine($"skeleton: couldn't run it in obs: {e.Message}"); }
    }

    static string Hash(string s) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    static ValueTask Send(ClientWebSocket ws, int op, JsonObject d, CancellationToken ct) =>
        ws.SendAsync(Encoding.UTF8.GetBytes(new JsonObject { ["op"] = op, ["d"] = d }.ToJsonString()).AsMemory(),
            WebSocketMessageType.Text, true, ct);

    static async Task<JsonNode> Receive(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[4096];
        using var ms = new MemoryStream();
        WebSocketReceiveResult r;
        do
        {
            r = await ws.ReceiveAsync(buffer, ct);
            if (r.MessageType == WebSocketMessageType.Close) throw new Exception(ws.CloseStatusDescription ?? "connection closed");
            ms.Write(buffer, 0, r.Count);
        } while (!r.EndOfMessage);
        return JsonNode.Parse(ms.ToArray())!;
    }
}
