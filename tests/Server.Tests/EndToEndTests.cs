using System.Net.Sockets;
using TournoiDelom.Bot;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using TournoiDelom.Server;

namespace TournoiDelom.Tests;

/// <summary>Real TCP server, real network client of the mod, and bots.</summary>
public sealed class EndToEndTests : IAsyncLifetime
{
    private readonly CancellationTokenSource _stop = new();
    private readonly TcpHost _host = new(0, new Hub());
    private Task _run;

    public Task InitializeAsync()
    {
        _host.Start();
        _run = _host.RunAsync(_stop.Token);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _stop.Cancel();
        await _run;
    }

    private static T WaitFor<T>(NetClient net, Action pump = null, int timeoutMs = 15_000) where T : Message
    {
        for (long end = Environment.TickCount64 + timeoutMs; Environment.TickCount64 < end;)
        {
            while (net.TryReceive(out var m))
                if (m is T found) return found;
            pump?.Invoke();
            Thread.Sleep(5);
        }
        throw new TimeoutException(typeof(T).Name);
    }

    [Fact]
    public void Partie_complete_avec_host_spectateur_et_trois_bots()
    {
        using var host = new NetClient("127.0.0.1", _host.Port, "Host");
        WaitFor<Welcome>(host);
        host.Send(new CreateRoom
        {
            Name = "E2E", MaxPlayers = 8, IsPrivate = true, Password = "pw",
            Settings = new RoomSettings { WinCondition = WinCondition.MaxCombo }
        });
        var room = WaitFor<RoomState>(host).Room;
        host.Send(new SetSpectator { Spectator = true });

        var bots = Enumerable.Range(1, 3)
            .Select(i => new BotPlayer("127.0.0.1", _host.Port, "Bot" + i, room.Id, "pw", 2, 200, i)).ToList();
        void Pump() => bots.ForEach(b => b.Update());
        try
        {
            while (room.Members.Count < 4) room = WaitFor<RoomState>(host, Pump).Room;
            host.Send(new SetMap { Map = Fixture.Map });
            while (!room.CanStart) room = WaitFor<RoomState>(host, Pump).Room;
            Assert.True(room.ManualStart);
            Assert.Null(room.StartsInMs);
            host.Send(new StartMatch());
            var results = WaitFor<MatchResults>(host, Pump, 30_000);
            Assert.Equal(3, results.Ranking.Count);
            Assert.All(results.Ranking, r => Assert.Equal(PlayStatus.Finished, r.Status));
            Assert.Equal(results.Ranking.Max(r => r.Score.MaxCombo), results.Ranking[0].Score.MaxCombo);
            Assert.True(results.Ranking[0].IsWinner);
        }
        finally { bots.ForEach(b => b.Dispose()); }
    }

    [Fact]
    public async Task Donnees_invalides_coupent_le_client_sans_toucher_le_serveur()
    {
        byte[][] garbage = [[0xFF, 0xFF, 0xFF, 0xFF], [0, 0, 0, 2, (byte)'{', (byte)'x'], [.. "GET / HTTP/1.1\r\n\r\n"u8]];
        foreach (var bytes in garbage)
        {
            using var raw = new TcpClient();
            await raw.ConnectAsync("127.0.0.1", _host.Port);
            await raw.GetStream().WriteAsync(bytes);
            using var timeout = new CancellationTokenSource(5000);
            int read;
            try { read = await raw.GetStream().ReadAsync(new byte[16], timeout.Token); }
            catch (IOException) { read = 0; }
            Assert.Equal(0, read);
        }
        using var ok = new NetClient("127.0.0.1", _host.Port, "Alice");
        Assert.Equal("Alice", WaitFor<Welcome>(ok).Name);
    }

    [Fact]
    public void Serveur_injoignable_donne_une_raison()
    {
        using var net = new NetClient("127.0.0.1", 1, "Alice");
        Assert.True(SpinWait.SpinUntil(() => net.IsClosed, 10_000));
        Assert.Contains("reach", net.CloseReason);
    }
}
