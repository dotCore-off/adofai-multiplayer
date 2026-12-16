using System.Net.Sockets;
using System.Runtime.InteropServices;
using TournoiDelom.Protocol;
using TournoiDelom.Server;

int port = ProtocolInfo.DefaultPort, maxRooms = 200;
for (int i = 0; i < args.Length; i++)
{
    string value = i + 1 < args.Length ? args[i + 1] : null;
    switch (args[i])
    {
        case "--port" when int.TryParse(value, out int p) && p is > 0 and < 65536: port = p; i++; break;
        case "--max-rooms" when int.TryParse(value, out int r) && r > 0: maxRooms = r; i++; break;
        default:
            Console.Error.WriteLine("Usage: TournoiDelom.Server [--port 27500] [--max-rooms 200]");
            return 1;
    }
}

static void Log(string text) => Console.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}");

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, c => { c.Cancel = true; stop.Cancel(); });

var host = new TcpHost(port, new Hub(maxRooms), log: Log);
try { host.Start(); }
catch (SocketException e)
{
    Console.Error.WriteLine($"Cannot open port {port}: {e.Message}");
    return 1;
}
Log($"TournoiDelom server ready on port {host.Port} (protocol {ProtocolInfo.Version}).");
await host.RunAsync(stop.Token);
Log("Server stopped.");
return 0;
