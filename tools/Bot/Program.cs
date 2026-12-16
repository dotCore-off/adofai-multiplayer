using TournoiDelom.Bot;
using TournoiDelom.Protocol;

string server = "127.0.0.1", room = null, password = null;
int port = ProtocolInfo.DefaultPort, count = 3, seconds = 30, interval = 200;
for (int i = 0; i + 1 < args.Length; i += 2)
{
    string v = args[i + 1];
    switch (args[i])
    {
        case "--server":
            int colon = v.LastIndexOf(':');
            server = colon < 0 ? v : v[..colon];
            if (colon >= 0) port = int.Parse(v[(colon + 1)..]);
            break;
        case "--room": room = v; break;
        case "--password": password = v; break;
        case "--count": count = int.Parse(v); break;
        case "--seconds": seconds = int.Parse(v); break;
        case "--interval": interval = Math.Max(10, int.Parse(v)); break;
    }
}
if (room == null)
{
    Console.Error.WriteLine("Usage: TournoiDelom.Bot --room CODE [--password PWD] [--server 127.0.0.1:27500] [--count 3] [--seconds 30] [--interval 200]");
    return 1;
}

var bots = Enumerable.Range(1, count).Select(i =>
{
    var bot = new BotPlayer(server, port, "Bot " + i, room, password, seconds, interval, Environment.TickCount + i * 7919);
    bot.Log += text => Console.WriteLine($"[{bot.Name}] {text}");
    return bot;
}).ToList();

bool stop = false;
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop = true; };
Console.WriteLine($"{count} bot(s) heading to room {room}. Press Ctrl+C to stop.");
while (!stop && bots.Exists(b => !b.IsClosed))
{
    foreach (var b in bots) b.Update();
    Thread.Sleep(10);
}
foreach (var b in bots.Where(b => b.IsClosed)) Console.WriteLine($"[{b.Name}] {b.CloseReason}");
bots.ForEach(b => b.Dispose());
return 0;
