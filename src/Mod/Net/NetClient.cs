using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using TournoiDelom.Protocol;

namespace TournoiDelom.Net
{
    /// <summary>
    /// Connection to the server. Sockets live on their own threads; the caller reads messages with <see cref="TryReceive"/> from its own. Doesn't
    /// depend on Unity: used as is by the bot and the tests.
    /// </summary>
    public sealed class NetClient : IDisposable
    {
        private const int ConnectTimeoutMs = 6000;
        private const int SilenceTimeoutMs = 20000; // the server sends a ping every 3 s

        private readonly ConcurrentQueue<Message> _inbox = new ConcurrentQueue<Message>();
        private readonly BlockingCollection<Message> _outbox = new BlockingCollection<Message>();
        private readonly TcpClient _tcp = new TcpClient();
        private int _closed;

        /// <summary>Why the connection was lost, or null while it lives.</summary>
        public string CloseReason { get; private set; }
        public bool IsClosed => Volatile.Read(ref _closed) != 0;

        public NetClient(string host, int port, string name, bool knowsAccounts = false)
        {
            _outbox.Add(new Hello { Protocol = ProtocolInfo.Version, Name = name, StartsManually = true, KnowsAccounts = knowsAccounts });
            new Thread(() => Run(host, port)) { IsBackground = true, Name = "TournoiDelom network" }.Start();
        }

        public bool TryReceive(out Message message) => _inbox.TryDequeue(out message);

        public void Send(Message message)
        {
            try { _outbox.Add(message); }
            catch (InvalidOperationException) { } // already closed
        }

        public void Dispose() => Close("Disconnected.");

        private void Run(string host, int port)
        {
            try
            {
                if (!_tcp.ConnectAsync(host, port).Wait(ConnectTimeoutMs))
                {
                    Close("The server is not responding.");
                    return;
                }
                _tcp.NoDelay = true;
                _tcp.ReceiveTimeout = SilenceTimeoutMs;
                var stream = _tcp.GetStream();
                new Thread(() => WriteLoop(stream)) { IsBackground = true, Name = "TournoiDelom send" }.Start();

                var header = new byte[4];
                while (!IsClosed)
                {
                    ReadExactly(stream, header);
                    var body = new byte[Wire.DecodeLength(header)];
                    ReadExactly(stream, body);
                    var message = Wire.Decode(body);
                    // Answered here and not on the main thread, which loading a level can block for a long time.
                    if (message is Ping ping) Send(new Pong { Stamp = ping.Stamp });
                    else _inbox.Enqueue(message);
                }
            }
            catch (AggregateException) { Close("Could not reach the server."); }
            catch (InvalidDataException) { Close("Unreadable answer from the server (different version?)."); }
            catch (Exception) { Close("Lost connection to the server."); }
        }

        private void WriteLoop(NetworkStream stream)
        {
            try
            {
                foreach (var message in _outbox.GetConsumingEnumerable())
                {
                    var frame = Wire.Encode(message);
                    stream.Write(frame, 0, frame.Length);
                }
            }
            catch (Exception) { Close("Lost connection to the server."); }
        }

        private static void ReadExactly(Stream stream, byte[] buffer)
        {
            for (int done = 0; done < buffer.Length;)
            {
                int n = stream.Read(buffer, done, buffer.Length - done);
                if (n == 0) throw new EndOfStreamException();
                done += n;
            }
        }

        private void Close(string reason)
        {
            CloseReason = CloseReason ?? reason;
            if (Interlocked.Exchange(ref _closed, 1) != 0) return;
            _outbox.CompleteAdding();
            _tcp.Close();
        }
    }
}
