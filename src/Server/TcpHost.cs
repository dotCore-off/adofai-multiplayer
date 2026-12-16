using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using TournoiDelom.Protocol;

namespace TournoiDelom.Server;

/// <summary>Relie les sockets au <see cref="Hub"/>. Toute la logique passe par une seule boucle, donc sans verrou.</summary>
public sealed class TcpHost(int port, Hub hub, int maxClients = 500, Action<string> log = null)
{
    private const int MaxQueuedFrames = 512;
    private const int MaxMessagesPerSecond = 80;

    private readonly TcpListener _listener = new(IPAddress.IPv6Any, port) { Server = { DualMode = true } };
    private readonly Channel<Action> _events = Channel.CreateUnbounded<Action>(new UnboundedChannelOptions { SingleReader = true });
    private int _clients;

    /// <summary>Port réellement utilisé (utile quand on demande le port 0).</summary>
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    private static long Now => Environment.TickCount64;

    public void Start() => _listener.Start();

    public async Task RunAsync(CancellationToken stop)
    {
        var accept = AcceptLoop(stop);
        var ticks = TickLoop(stop);
        try
        {
            await foreach (var action in _events.Reader.ReadAllAsync(stop))
            {
                try { action(); }
                catch (Exception e) { log?.Invoke("Internal error: " + e); }
            }
        }
        catch (OperationCanceledException) { }
        _listener.Stop();
        await Task.WhenAll(accept, ticks);
    }

    private async Task TickLoop(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        try
        {
            while (await timer.WaitForNextTickAsync(stop)) _events.Writer.TryWrite(() => hub.Tick(Now));
        }
        catch (OperationCanceledException) { }
    }

    private async Task AcceptLoop(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(stop); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException e)
            {
                log?.Invoke("Incoming connection refused: " + e.Message);
                continue;
            }
            if (Volatile.Read(ref _clients) >= maxClients)
            {
                client.Dispose();
                continue;
            }
            Interlocked.Increment(ref _clients);
            _ = ServeAsync(client, stop);
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken stop)
    {
        var peer = new TcpPeer(client);
        var id = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            client.NoDelay = true;
            var stream = client.GetStream();
            _events.Writer.TryWrite(() => id.SetResult(hub.Connect(peer, Now)));
            int session = await id.Task.WaitAsync(stop);
            log?.Invoke($"#{session} connected ({client.Client.RemoteEndPoint})");
            var writer = peer.WriteLoop(stream);

            var header = new byte[4];
            long window = Now;
            int count = 0;
            while (true)
            {
                await stream.ReadExactlyAsync(header, stop);
                var body = new byte[Wire.DecodeLength(header)];
                await stream.ReadExactlyAsync(body, stop);

                if (Now - window >= 1000) { window = Now; count = 0; }
                if (++count > MaxMessagesPerSecond) throw new InvalidDataException("too many messages");

                var message = Wire.Decode(body);
                _events.Writer.TryWrite(() => hub.Receive(session, message, Now));
            }
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException) { }
        catch (InvalidDataException e) { log?.Invoke("Client dropped: " + e.Message); }
        catch (Exception e) { log?.Invoke("Client error: " + e); }
        finally
        {
            peer.Close();
            if (id.Task.IsCompletedSuccessfully)
            {
                int session = id.Task.Result;
                _events.Writer.TryWrite(() => hub.Disconnect(session, Now));
                log?.Invoke($"#{session} disconnected");
            }
            Interlocked.Decrement(ref _clients);
        }
    }

    private sealed class TcpPeer(TcpClient client) : IPeer
    {
        // Un client trop lent pour vider sa file est déconnecté plutôt que de faire gonfler la mémoire.
        private readonly Channel<byte[]> _out = Channel.CreateBounded<byte[]>(MaxQueuedFrames);

        public void Send(Message message)
        {
            if (!_out.Writer.TryWrite(Wire.Encode(message))) Close();
        }

        /// <summary>Laisse partir les messages déjà en file, puis ferme.</summary>
        public void Close()
        {
            if (_out.Writer.TryComplete()) _ = CloseSoon();
        }

        private async Task CloseSoon()
        {
            await Task.Delay(500);
            client.Dispose();
        }

        public async Task WriteLoop(NetworkStream stream)
        {
            try
            {
                await foreach (var frame in _out.Reader.ReadAllAsync()) await stream.WriteAsync(frame);
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException) { Close(); }
        }
    }
}
