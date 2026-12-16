using System.Buffers.Binary;
using System.Security.Cryptography;

namespace TournoiDelom.Server;

/// <summary>
/// Checks that a player owns the game. Their Steam client holds a ticket signed by Steam, which can be verified without asking Steam anything and
/// without an API key. It proves ownership, not the name: that one is declared by the mod.
/// </summary>
public sealed class SteamTickets(RSA steam, uint appId)
{
    private const uint Game = 977950;
    private const int SignatureBytes = 128;

    /// <summary>Public key of Steam, the same for every application.</summary>
    private const string SteamKey =
        "MIGdMA0GCSqGSIb3DQEBAQUAA4GLADCBhwKBgQDf7BrWLBBmLBc1OhSwfFkRf53T2Ct64+AVzRkeRuh7h3SiGEYxqQMUeYKO6UWiSRKpI2hzic9pobFhRr3Bvr/WARvY" +
        "gdTckPv+T1JzZsuVcNfFjrocejN1oWI0Rrtgt4Bo+hOneoo3S57G9F1fOpn5nsQ66WOiu4gZKODnFMBCiQIBEQ==";

    public static SteamTickets ForGame()
    {
        var key = RSA.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(SteamKey), out _);
        return new SteamTickets(key, Game);
    }

    /// <param name="ticket">What GetAuthSessionTicket returns: a token, the session, then the signed part, each after its length.</param>
    public bool ProvesOwnership(byte[] ticket, DateTimeOffset now)
    {
        var rest = ticket.AsSpan();
        if (!TrySkip(ref rest) || !TrySkip(ref rest) || rest.Length < 4) return false;
        rest = rest[4..];

        // Length (its own 4 bytes included), version, SteamID (8 bytes), application, two addresses, flags, creation, expiry, then the licenses.
        if (rest.Length < 40 + SignatureBytes) return false;
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(rest);
        if (length < 40 || length > rest.Length - SignatureBytes) return false;
        var signed = rest[..(int)length];
        return BinaryPrimitives.ReadUInt32LittleEndian(signed[16..]) == appId
            && BinaryPrimitives.ReadUInt32LittleEndian(signed[36..]) > now.ToUnixTimeSeconds()
            && steam.VerifyData(signed, rest.Slice((int)length, SignatureBytes), HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1);
    }

    private static bool TrySkip(ref Span<byte> data)
    {
        if (data.Length < 4 || BinaryPrimitives.ReadUInt32LittleEndian(data) is var length && length > data.Length - 4) return false;
        data = data[(4 + (int)length)..];
        return true;
    }
}
