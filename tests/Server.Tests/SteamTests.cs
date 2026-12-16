using System.Security.Cryptography;
using TournoiDelom.Protocol;
using TournoiDelom.Server;

namespace TournoiDelom.Tests;

/// <summary>Server with Steam accounts, where a key made for the tests takes the place of Steam's.</summary>
public class SteamTests
{
    private const uint Game = 977950;
    private static readonly RSA Steam = RSA.Create(1024);
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly Hub _hub = new(steam: new SteamTickets(Steam, Game));

    private static byte[] Ticket(uint app = Game, int days = 10, RSA key = null, int licenses = 2)
    {
        var signed = new MemoryStream();
        var w = new BinaryWriter(signed);
        w.Write(40 + 2 + 4 * licenses + 2 + 2);
        w.Write(4);
        w.Write(76561197960287930UL);
        w.Write(app);
        w.Write(0);
        w.Write(0);
        w.Write(0);
        w.Write((uint)Now.AddDays(-1).ToUnixTimeSeconds());
        w.Write((uint)Now.AddDays(days).ToUnixTimeSeconds());
        w.Write((ushort)licenses);
        for (int i = 0; i < licenses; i++) w.Write(1000 + i);
        w.Write((ushort)0);
        w.Write((ushort)0);
        byte[] part = signed.ToArray(), signature = (key ?? Steam).SignData(part, HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1);

        var all = new MemoryStream();
        w = new BinaryWriter(all);
        w.Write(20);
        w.Write(new byte[20]);
        w.Write(24);
        w.Write(new byte[24]);
        w.Write(part.Length + signature.Length);
        w.Write(part);
        w.Write(signature);
        return all.ToArray();
    }

    private Client Connect(Hello hello)
    {
        var c = new Client(new Fixture());
        hello.Protocol = ProtocolInfo.Version;
        _hub.Receive(_hub.Connect(c, 0), (Hello)Wire.Decode(Wire.Encode(hello)[4..]), 0);
        return c;
    }

    [Fact]
    public void A_player_who_owns_the_game_gets_in_under_their_steam_name()
    {
        Assert.Equal("Alice", Connect(new Hello { Name = "Alice", SteamTicket = Ticket(), KnowsAccounts = true }).Last<Welcome>().Name);
        Assert.Equal("Player", Connect(new Hello { Name = "<>", SteamTicket = Ticket(), KnowsAccounts = true }).Last<Welcome>().Name);
    }

    [Fact]
    public void The_server_asks_for_a_ticket_then_accepts_it_on_the_same_connection()
    {
        var c = new Client(new Fixture());
        int id = _hub.Connect(c, 0);
        _hub.Receive(id, new Hello { Protocol = ProtocolInfo.Version, Name = "Typed", KnowsAccounts = true }, 0);
        Assert.True(c.Last<Accounts>().Steam);
        Assert.False(c.Closed);
        Assert.Null(c.Last<Welcome>());
        _hub.Receive(id, new Hello { Protocol = ProtocolInfo.Version, Name = "Alice", SteamTicket = Ticket(), KnowsAccounts = true }, 0);
        Assert.Equal("Alice", c.Last<Welcome>().Name);
    }

    [Fact]
    public void An_older_mod_is_told_to_update()
    {
        var c = Connect(new Hello { Name = "Alice" });
        Assert.True(c.Closed);
        Assert.Contains("update the mod", c.Last<ServerError>().Text);
        Assert.Null(c.Last<Accounts>()); // unknown to it: it would close the connection without a reason
    }

    [Fact]
    public void Without_a_valid_ticket_nobody_gets_in()
    {
        var tickets = new List<byte[]>
        {
            Ticket(app: 480), Ticket(days: -1), Ticket(key: RSA.Create(1024)), Array.Empty<byte>(), new byte[20], new byte[500],
            Enumerable.Repeat((byte)0xFF, 500).ToArray()
        };
        var edited = Ticket();
        edited[4 + 20 + 4 + 24 + 4 + 8] ^= 1; // another SteamID
        tickets.Add(edited);
        for (int cut = 1; cut < Ticket().Length; cut += 7) tickets.Add(Ticket()[..^cut]);
        foreach (var ticket in tickets)
        {
            var c = Connect(new Hello { Name = "Eve", SteamTicket = ticket, KnowsAccounts = true });
            Assert.True(c.Closed);
            Assert.True(c.Last<ServerError>().Fatal);
            Assert.Null(c.Last<Welcome>());
        }
    }

    [Fact]
    public void The_key_of_steam_is_readable_and_refuses_forged_tickets() => Assert.False(SteamTickets.ForGame().ProvesOwnership(Ticket(), Now));

    [Fact]
    public void Without_steam_accounts_the_server_asks_for_a_name_or_takes_the_typed_one()
    {
        var f = new Fixture();
        var asks = f.Connect(null, hello: false).Do(new Hello { Protocol = ProtocolInfo.Version, KnowsAccounts = true });
        Assert.False(asks.Last<Accounts>().Steam);
        Assert.False(asks.Closed);
        Assert.Equal("Alice", asks.Do(new Hello { Protocol = ProtocolInfo.Version, Name = "Alice", KnowsAccounts = true }).Last<Welcome>().Name);
        Assert.True(f.Connect(null, hello: false).Do(new Hello { Protocol = ProtocolInfo.Version, Name = "x", KnowsAccounts = true }).Closed);
        Assert.True(f.Connect("").Closed);
    }
}
