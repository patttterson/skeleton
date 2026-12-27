using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

static class Local
{
    public static async Task Listen(int port, Action run)
    {
        var listener = new TcpListener(IPAddress.Loopback, port);
        try { listener.Start(); }
        catch (SocketException e) { Console.WriteLine($"skeleton: can't listen on port {port}: {e.Message}"); return; }
        while (true)
        {
            try { _ = Handle(await listener.AcceptTcpClientAsync(), run); }
            catch (SocketException) { }
        }
    }

    static async Task Handle(TcpClient client, Action run)
    {
        try
        {
            using (client)
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII);
                var request = await reader.ReadLineAsync(cts.Token);
                var fromSite = false;
                while (await reader.ReadLineAsync(cts.Token) is { Length: > 0 } header)
                    fromSite |= header.Replace(" ", "").Equals("sec-fetch-site:cross-site", StringComparison.OrdinalIgnoreCase);

                var ok = request?.StartsWith("GET /run ") == true && !fromSite;
                if (ok) run();
                var status = ok ? "204 No Content" : fromSite ? "403 Forbidden" : "404 Not Found";
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\n{(ok ? "" : "Content-Length: 0\r\n")}Connection: close\r\n\r\n"), cts.Token);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException) { }
    }
}
