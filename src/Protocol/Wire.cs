using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TournoiDelom.Protocol
{
    /// <summary>
    /// Frame = length (4 bytes, big-endian) + UTF-8 JSON {"t": type, "d": data}. The type is looked up in a closed list: a client can't have anything
    /// else instantiated.
    /// </summary>
    public static class Wire
    {
        private static readonly Dictionary<string, Type> Types = typeof(Message).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(Message)) && !t.IsAbstract)
            .ToDictionary(t => t.Name);

        private static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.None,
            NullValueHandling = NullValueHandling.Ignore,
            MaxDepth = 16
        };

        public static byte[] Encode(Message message)
        {
            string data = JsonConvert.SerializeObject(message, message.GetType(), Json);
            string json = "{\"t\":\"" + message.GetType().Name + "\",\"d\":" + data + "}";
            int size = Encoding.UTF8.GetByteCount(json);
            if (size > ProtocolInfo.MaxFrameBytes) throw new InvalidDataException("Message too large.");
            var frame = new byte[4 + size];
            frame[0] = (byte)(size >> 24);
            frame[1] = (byte)(size >> 16);
            frame[2] = (byte)(size >> 8);
            frame[3] = (byte)size;
            Encoding.UTF8.GetBytes(json, 0, json.Length, frame, 4);
            return frame;
        }

        /// <exception cref="InvalidDataException">Length out of range.</exception>
        public static int DecodeLength(byte[] header)
        {
            int size = (header[0] << 24) | (header[1] << 16) | (header[2] << 8) | header[3];
            if (size <= 0 || size > ProtocolInfo.MaxFrameBytes) throw new InvalidDataException("Invalid frame length.");
            return size;
        }

        /// <exception cref="InvalidDataException">Invalid JSON or unknown type.</exception>
        public static Message Decode(byte[] body)
        {
            try
            {
                using (var reader = new JsonTextReader(new StringReader(Encoding.UTF8.GetString(body))) { MaxDepth = 16 })
                {
                    var root = JObject.Load(reader);
                    string name = (string)root["t"];
                    if (name == null || !Types.TryGetValue(name, out var type))
                        throw new InvalidDataException("Unknown message.");
                    var message = (Message)(root["d"] ?? new JObject()).ToObject(type, JsonSerializer.Create(Json));
                    return message ?? throw new InvalidDataException("Empty message.");
                }
            }
            catch (Exception e) when (!(e is InvalidDataException))
            {
                throw new InvalidDataException("Unreadable message.", e);
            }
        }
    }
}
