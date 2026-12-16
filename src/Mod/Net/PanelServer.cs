using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace TournoiDelom.Net
{
    /// <summary>
    /// Petit serveur web de la fenêtre de contrôle, joignable seulement depuis cet ordinateur et par qui connaît la clé de son
    /// adresse. La page demande l'état et le serveur retient la réponse jusqu'à un changement : rien n'est envoyé pour rien.
    /// Ne dépend pas d'Unity : l'appelant publie l'état et récupère les actions depuis son propre fil.
    /// </summary>
    public sealed class PanelServer : IDisposable
    {
        private const int MaxHeaderBytes = 8192, MaxBodyBytes = 4096, MaxClients = 32;
        private const int HoldMs = 1000, SocketTimeoutMs = 4000;
        /// <summary>Sans demande depuis ce délai, la fenêtre est considérée comme fermée.</summary>
        private const int SeenMs = 4000;

        private readonly TcpListener _listener;
        private readonly string _key;
        private readonly Func<string, byte[]> _file;
        private readonly ConcurrentQueue<string> _actions = new ConcurrentQueue<string>();
        private readonly object _lock = new object();
        private string _state = "{}";
        private int _version = 1, _clients;
        private DateTime _seen = DateTime.MinValue;
        private bool _closed;

        public int Port { get; }
        public string Url => "http://127.0.0.1:" + Port + "/" + _key + "/";

        /// <param name="file">Contenu d'un fichier de la page (« index.html », « clown.png »...), null s'il n'existe pas.</param>
        public PanelServer(string key, int preferredPort, Func<string, byte[]> file)
        {
            _key = key;
            _file = file;
            _listener = new TcpListener(IPAddress.Loopback, preferredPort);
            try { _listener.Start(); }
            catch (SocketException)
            {
                _listener = new TcpListener(IPAddress.Loopback, 0); // port pris : n'importe quel autre
                _listener.Start();
            }
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            new Thread(AcceptLoop) { IsBackground = true, Name = "TournoiDelom panel" }.Start();
        }

        public static string NewKey()
        {
            var bytes = new byte[16];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>Une page est ouverte et suit l'état.</summary>
        public bool IsWatched
        {
            get { lock (_lock) return (DateTime.UtcNow - _seen).TotalMilliseconds < SeenMs; }
        }

        /// <summary>Attend une nouvelle demande avant de considérer la page comme ouverte.</summary>
        public void Forget()
        {
            lock (_lock) _seen = DateTime.MinValue;
        }

        public void Publish(string json)
        {
            lock (_lock)
            {
                if (json == _state) return;
                _state = json;
                _version++;
                Monitor.PulseAll(_lock);
            }
        }

        /// <summary>Action demandée par la page, en JSON. Contenu non vérifié.</summary>
        public bool TryReceive(out string action) => _actions.TryDequeue(out action);

        public void Dispose()
        {
            lock (_lock)
            {
                _closed = true;
                Monitor.PulseAll(_lock);
            }
            _listener.Stop();
        }

        private void AcceptLoop()
        {
            while (true)
            {
                TcpClient client;
                try { client = _listener.AcceptTcpClient(); }
                catch (Exception e) when (e is SocketException || e is ObjectDisposedException || e is InvalidOperationException)
                {
                    lock (_lock) if (_closed) return;
                    Thread.Sleep(50);
                    continue;
                }
                if (Interlocked.Increment(ref _clients) > MaxClients)
                {
                    Interlocked.Decrement(ref _clients);
                    client.Close();
                    continue;
                }
                // Un fil par demande : la plupart attendent un changement, elles occuperaient la réserve commune du jeu.
                new Thread(() =>
                {
                    try { Serve(client); }
                    catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException) { } // page fermée
                    finally
                    {
                        client.Close();
                        Interlocked.Decrement(ref _clients);
                    }
                }) { IsBackground = true, Name = "TournoiDelom panel request" }.Start();
            }
        }

        private void Serve(TcpClient client)
        {
            client.NoDelay = true;
            client.ReceiveTimeout = client.SendTimeout = SocketTimeoutMs;
            var stream = client.GetStream();
            if (!Read(stream, out string method, out string target, out string host, out string body))
            {
                Respond(stream, "400 Bad Request", "text/plain", null);
                DiscardRest(client, stream);
                return;
            }
            // L'hôte est vérifié aussi : un site ne doit pas pouvoir passer par un nom de domaine qui mène ici.
            string prefix = "/" + _key + "/";
            if (host != "127.0.0.1:" + Port || !target.StartsWith(prefix, StringComparison.Ordinal))
            {
                Respond(stream, "404 Not Found", "text/plain", null);
                return;
            }
            string path = target.Substring(prefix.Length), query = "";
            int mark = path.IndexOf('?');
            if (mark >= 0)
            {
                query = path.Substring(mark + 1);
                path = path.Substring(0, mark);
            }
            if (method == "POST" && path == "action")
            {
                _actions.Enqueue(body);
                Respond(stream, "204 No Content", null, null);
            }
            else if (method == "GET" && path == "state") Respond(stream, "200 OK", "application/json", WaitState(query));
            else
            {
                byte[] file = method == "GET" ? _file(path.Length == 0 ? "index.html" : path) : null;
                if (file == null) Respond(stream, "404 Not Found", "text/plain", null);
                else Respond(stream, "200 OK", path.EndsWith(".png") ? "image/png" : "text/html; charset=utf-8", file);
            }
        }

        /// <summary>Fermer avec des données non lues couperait la connexion avant que la réponse arrive. On en lit donc le reste, dans une certaine limite.</summary>
        private static void DiscardRest(TcpClient client, Stream stream)
        {
            client.Client.Shutdown(SocketShutdown.Send);
            client.ReceiveTimeout = 500;
            var rest = new byte[4096];
            for (int i = 0; i < 16 && stream.Read(rest, 0, rest.Length) > 0; i++) { }
        }

        /// <summary>« v=12 » : attend une version différente de celle que la page connaît déjà.</summary>
        private byte[] WaitState(string query)
        {
            int known = query.StartsWith("v=") && int.TryParse(query.Substring(2), NumberStyles.None, CultureInfo.InvariantCulture, out int v) ? v : 0;
            lock (_lock)
            {
                _seen = DateTime.UtcNow;
                if (known == _version && !_closed) Monitor.Wait(_lock, HoldMs);
                return Encoding.UTF8.GetBytes("{\"v\":" + _version.ToString(CultureInfo.InvariantCulture) + ",\"s\":" + _state + "}");
            }
        }

        private static bool Read(Stream stream, out string method, out string target, out string host, out string body)
        {
            method = target = host = body = "";
            var buffer = new byte[MaxHeaderBytes + MaxBodyBytes];
            int length = 0, end = -1;
            while (end < 0)
            {
                if (length >= MaxHeaderBytes) return false;
                int read = stream.Read(buffer, length, MaxHeaderBytes - length);
                if (read == 0) return false;
                length += read;
                for (int i = Math.Max(3, length - read); i < length && end < 0; i++)
                    if (buffer[i] == '\n' && buffer[i - 1] == '\r' && buffer[i - 2] == '\n' && buffer[i - 3] == '\r') end = i + 1;
            }
            var lines = Encoding.ASCII.GetString(buffer, 0, end).Split(new[] { "\r\n" }, StringSplitOptions.None);
            var request = lines[0].Split(' ');
            if (request.Length != 3) return false;
            method = request[0];
            target = request[1];
            int size = 0;
            foreach (string line in lines)
            {
                int colon = line.IndexOf(':');
                if (colon < 0) continue;
                string name = line.Substring(0, colon).Trim().ToLowerInvariant(), value = line.Substring(colon + 1).Trim();
                if (name == "host") host = value;
                else if (name == "content-length" && (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out size) || size > MaxBodyBytes)) return false;
            }
            while (length < end + size)
            {
                int read = stream.Read(buffer, length, end + size - length);
                if (read == 0) return false;
                length += read;
            }
            body = Encoding.UTF8.GetString(buffer, end, size);
            return true;
        }

        private static void Respond(Stream stream, string status, string type, byte[] content)
        {
            content = content ?? Array.Empty<byte>();
            string header = "HTTP/1.1 " + status + "\r\nConnection: close\r\nContent-Length: " + content.Length.ToString(CultureInfo.InvariantCulture)
                + (type == null ? "" : "\r\nContent-Type: " + type)
                + "\r\nCache-Control: " + (type == "image/png" ? "max-age=86400" : "no-store")
                + "\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer"
                + "\r\nContent-Security-Policy: default-src 'self'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; frame-ancestors 'none'\r\n\r\n";
            byte[] head = Encoding.ASCII.GetBytes(header), all = new byte[head.Length + content.Length];
            Buffer.BlockCopy(head, 0, all, 0, head.Length);
            Buffer.BlockCopy(content, 0, all, head.Length, content.Length);
            stream.Write(all, 0, all.Length);
            stream.Flush();
        }
    }
}
