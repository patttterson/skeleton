using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        AttachConsole(-1);
        var url = args.FirstOrDefault(a => a.StartsWith("http")) ?? Environment.GetEnvironmentVariable("SKELETON_URL");
        if (url == null)
        {
            Fail("usage: skeleton.exe \"https://[domain]/obs/redeem.html?key=...&reward=...\"");
            return;
        }
        var q = HttpUtility.ParseQueryString(new Uri(url).Query);
        if (q["key"] == null && q["token"] == null)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", Overlay.Pipe, PipeDirection.Out);
                pipe.Connect(100);
                return;
            }
            catch (TimeoutException) { }
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            try { await new Overlay(new Uri(url)).Start(); }
            catch (Exception e) { Fail(e.Message); app.Shutdown(1); }
        };
        app.Run();
    }

    static void Fail(string msg)
    {
        Console.Error.WriteLine($"skeleton: {msg}");
        MessageBox.Show(msg, "skeleton", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
}

record Auth(string AccessToken, string ClientId, string UserId);

class Overlay(Uri page)
{
    const double G = 1.2128, DX = -737.6, DY = -25.5;
    const string EventSub = "wss://eventsub.wss.twitch.tv/ws";
    public const string Pipe = "skeleton";

    readonly HttpClient http = new();
    readonly System.Collections.Specialized.NameValueCollection q = HttpUtility.ParseQueryString(page.Query);
    readonly string origin = page.GetLeftPart(UriPartial.Authority);
    byte[][] frames = [];
    ClientWebSocket? current;
    int keepalive = 30;

    static void Log(string msg) => Console.WriteLine($"skeleton: {msg}");
    double Opt(string name, double def) =>
        double.TryParse(q[name], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : def;
    bool Has(string name) => q[name] != null || (q.GetValues(null)?.Contains(name) ?? false);
    string? Key => q["key"];
    string? Token => q["token"];
    string? Reward => q["reward"]?.ToLowerInvariant();

    public async Task Start()
    {
        frames = await Task.WhenAll(Enumerable.Range(0, 33).Select(i => http.GetByteArrayAsync($"{origin}/frames/frame_{i}.webp")));
        try { Decode(0, 1280); }
        catch (NotSupportedException)
        {
            throw new Exception("can't decode webp - install \"WebP Image Extensions\" from the Microsoft Store");
        }
        if (Has("once")) RunSkeleton();
        if (Key != null || Token != null)
        {
            _ = Connect(EventSub, false);
            ListenPipe();
        }
        else if (!Has("once")) throw new Exception("url needs key= or token=");
    }

    BitmapSource Decode(int i, int width)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.None;
        bmp.StreamSource = new MemoryStream(frames[i]);
        bmp.DecodePixelWidth = Math.Max(1, width);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    List<(int frame, double scale, double x, double y)> PlanRun(double W, double V)
    {
        var want = Opt("size", 15) / 100 * (V / 420);
        int n = 0;
        double s;
        while (true)
        {
            var g = Math.Pow(G, n);
            s = W / (1280 - 140 * g - DX * (g - 1) / (G - 1));
            if (s <= want || n >= 6) break;
            n++;
        }
        var gn = Math.Pow(G, n);
        var bottom = s * (530 * gn + DY * (gn - 1) / (G - 1));
        var ox = W - 1280 * s;
        var oy = (V - 50 * s - bottom) / 2;

        var seq = new List<(int i, int k)>();
        for (int i = 1; i < 14; i++) seq.Add((i, 0));
        for (int k = 0; k < n; k++) for (int i = 14; i < 24; i++) seq.Add((i, k));
        for (int i = 14; i < 33; i++) seq.Add((i, n));

        return seq.Select(t =>
        {
            var gk = Math.Pow(G, t.k);
            var sk = (gk - 1) / (G - 1);
            return (t.i, s * gk, ox + s * DX * sk, oy + s * DY * sk);
        }).ToList();
    }

    void RunSkeleton()
    {
        double W = SystemParameters.PrimaryScreenWidth, V = SystemParameters.PrimaryScreenHeight;
        var dpi = GetSystemMetrics(SM_CXSCREEN) / W;
        var steps = PlanRun(W, V);
        running++;

        var win = CreateWindowEx(WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST,
            "STATIC", "skeleton", WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        void Show(int t)
        {
            var (frame, scale, x, y) = steps[t];
            Present(win, Frame(frame, (int)Math.Round(1280 * scale * dpi)), (int)Math.Round(x * dpi), (int)Math.Round(y * dpi));
        }

        var fps = Opt("fps", 40);
        var sw = Stopwatch.StartNew();
        var last = 0;
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(1) };
        timer.Tick += (_, _) =>
        {
            var t = (int)(sw.Elapsed.TotalSeconds * fps);
            if (t >= steps.Count)
            {
                timer.Stop();
                DestroyWindow(win);
                if (--running == 0) ClearCache();
                if (Key == null && Token == null) Application.Current.Shutdown();
            }
            else if (t != last) Show(last = t);
        };
        Show(0);
        ShowWindow(win, SW_SHOWNOACTIVATE);
        timer.Start();
    }

    readonly Dictionary<(int frame, int width), (IntPtr dc, IntPtr bmp, IntPtr old, int w, int h)> cache = new();
    int running;

    (IntPtr dc, IntPtr bmp, IntPtr old, int w, int h) Frame(int i, int width)
    {
        if (cache.TryGetValue((i, width), out var f)) return f;
        var src = new FormatConvertedBitmap(Decode(i, width), PixelFormats.Pbgra32, null, 0);
        int w = src.PixelWidth, h = src.PixelHeight;
        var info = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        var dc = CreateCompatibleDC(IntPtr.Zero);
        var bmp = CreateDIBSection(dc, ref info, 0, out var bits, IntPtr.Zero, 0);
        src.CopyPixels(Int32Rect.Empty, bits, w * h * 4, w * 4);
        return cache[(i, width)] = (dc, bmp, SelectObject(dc, bmp), w, h);
    }

    void ClearCache()
    {
        foreach (var f in cache.Values)
        {
            SelectObject(f.dc, f.old);
            DeleteObject(f.bmp);
            DeleteDC(f.dc);
        }
        cache.Clear();
        GC.Collect();
    }

    static void Present(IntPtr hwnd, (IntPtr dc, IntPtr bmp, IntPtr old, int w, int h) f, int x, int y)
    {
        var pos = new POINT(x, y);
        var size = new POINT(f.w, f.h);
        var origin = new POINT(0, 0);
        var blend = new BLENDFUNCTION { SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
        if (!UpdateLayeredWindow(hwnd, IntPtr.Zero, ref pos, ref size, f.dc, ref origin, 0, ref blend, ULW_ALPHA))
            Log($"draw failed (win32 error {Marshal.GetLastWin32Error()})");
    }

    void ListenPipe()
    {
        var ui = Dispatcher.CurrentDispatcher;
        new Thread(() =>
        {
            while (true)
            {
                using var server = new NamedPipeServerStream(Pipe, PipeDirection.In, NamedPipeServerStream.MaxAllowedServerInstances);
                server.WaitForConnection();
                Log("triggered locally");
                ui.BeginInvoke(RunSkeleton);
            }
        }) { IsBackground = true }.Start();
    }

    async Task<Auth> GetAuth(bool force)
    {
        if (Key != null)
        {
            var res = await http.GetAsync($"{origin}/twitch/token?key={Uri.EscapeDataString(Key)}{(force ? "&force=1" : "")}");
            JsonNode? d = null;
            try { d = JsonNode.Parse(await res.Content.ReadAsStringAsync()); } catch { }
            if (!res.IsSuccessStatusCode) throw new Exception((string?)d?["error"] ?? $"token endpoint returned {(int)res.StatusCode}");
            return new((string)d!["access_token"]!, (string)d["client_id"]!, (string)d["user_id"]!);
        }
        var req = new HttpRequestMessage(HttpMethod.Get, "https://id.twitch.tv/oauth2/validate");
        req.Headers.TryAddWithoutValidation("Authorization", $"OAuth {Token}");
        var v = JsonNode.Parse(await (await http.SendAsync(req)).Content.ReadAsStringAsync());
        var userId = (string?)v?["user_id"] ?? throw new Exception("token is invalid or expired");
        return new(Token!, (string)v!["client_id"]!, userId);
    }

    async Task Subscribe(string sessionId)
    {
        foreach (var force in new[] { false, true })
        {
            var auth = await GetAuth(force);
            var body = new JsonObject
            {
                ["type"] = "channel.channel_points_custom_reward_redemption.add",
                ["version"] = "1",
                ["condition"] = new JsonObject { ["broadcaster_user_id"] = auth.UserId },
                ["transport"] = new JsonObject { ["method"] = "websocket", ["session_id"] = sessionId },
            };
            var req = new HttpRequestMessage(HttpMethod.Post, "https://api.twitch.tv/helix/eventsub/subscriptions")
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            req.Headers.Add("Client-Id", auth.ClientId);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
            var res = await http.SendAsync(req);
            if (res.IsSuccessStatusCode) { Log("listening for channel point redemptions"); return; }
            if ((int)res.StatusCode != 401 || Key == null) throw new Exception($"subscribe failed: {await res.Content.ReadAsStringAsync()}");
        }
        throw new Exception("subscribe failed after refreshing the token");
    }

    async Task Connect(string url, bool isReconnect)
    {
        var ws = new ClientWebSocket();
        if (!isReconnect) current = ws;
        try
        {
            using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
                await ws.ConnectAsync(new Uri(url), cts.Token);
            while (true)
            {
                var msg = JsonNode.Parse(await Receive(ws))!;
                var type = (string?)msg["metadata"]?["message_type"];
                var payload = msg["payload"]!;

                if (type == "session_welcome")
                {
                    keepalive = (int?)payload["session"]?["keepalive_timeout_seconds"] ?? keepalive;
                    if (isReconnect)
                    {
                        var old = current;
                        current = ws;
                        old?.Abort();
                        continue;
                    }
                }
                if (ws != current) continue;

                if (type == "session_welcome")
                {
                    try { await Subscribe((string)payload["session"]!["id"]!); }
                    catch (Exception e) { Log(e.Message); ws.Abort(); }
                }
                else if (type == "session_reconnect")
                    _ = Connect((string)payload["session"]!["reconnect_url"]!, true);
                else if (type == "notification")
                {
                    var r = payload["event"]!["reward"]!;
                    var title = (string)r["title"]!;
                    Log($"redeemed: {title}");
                    if (Reward == null || title.ToLowerInvariant() == Reward || (string?)r["id"] == Reward) RunSkeleton();
                }
            }
        }
        catch (OperationCanceledException) when (ws == current) { Log("no keepalive, reconnecting"); }
        catch (Exception) { }
        finally
        {
            ws.Dispose();
            if (ws == current)
            {
                current = null;
                Log("disconnected, reconnecting in 5s");
                await Task.Delay(5000);
                _ = Connect(EventSub, false);
            }
        }
    }

    async Task<string> Receive(ClientWebSocket ws)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(keepalive + 10));
        var buf = new byte[8192];
        using var ms = new MemoryStream();
        while (true)
        {
            var r = await ws.ReceiveAsync(buf, cts.Token);
            if (r.MessageType == WebSocketMessageType.Close) throw new WebSocketException("closed");
            ms.Write(buf, 0, r.Count);
            if (r.EndOfMessage) return Encoding.UTF8.GetString(ms.ToArray());
        }
    }

    const int WS_POPUP = unchecked((int)0x80000000), WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80,
        WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOPMOST = 0x8, SW_SHOWNOACTIVATE = 4, SM_CXSCREEN = 0, ULW_ALPHA = 2;
    const byte AC_SRC_ALPHA = 1;
    [StructLayout(LayoutKind.Sequential)] record struct POINT(int X, int Y);
    [StructLayout(LayoutKind.Sequential)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref POINT psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int exStyle, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, int usage, out IntPtr bits, IntPtr section, int offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
}
