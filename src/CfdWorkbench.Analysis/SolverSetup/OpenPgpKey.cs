using System.Security.Cryptography;
using System.Text;

namespace CfdWorkbench.Analysis.SolverSetup;

/// <summary>
/// The package source's signing key, read without a tool (Ruling 340, of.repo): the binary key ring apt reads, and the primary key's
/// fingerprint that setup checks against <see cref="Core.SolverSetup.RouteCatalogue.OpenFoamGpgFingerprint"/> before it writes the
/// key into the distro. Fails closed on anything it does not recognise.
/// </summary>
public static class OpenPgpKey
{
    private const string ArmorBegin = "-----BEGIN PGP PUBLIC KEY BLOCK-----";
    private const string ArmorEnd = "-----END PGP PUBLIC KEY BLOCK-----";
    private const int PublicKeyPacketTag = 6;
    private const int UserIdPacketTag = 13;
    private const int SignaturePacketTag = 2;

    /// <summary>The key ring as apt reads it from <c>signed-by=</c>: the armor removed, or the bytes as given when already binary.</summary>
    public static byte[] Dearmor(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length > 0 && (key[0] & 0x80) != 0) return key;

        string text = Encoding.ASCII.GetString(key).Replace("\r", "", StringComparison.Ordinal);
        int begin = text.IndexOf(ArmorBegin, StringComparison.Ordinal);
        int end = text.IndexOf(ArmorEnd, StringComparison.Ordinal);
        if (begin < 0 || end < begin)
            throw new FormatException("not an OpenPGP public key block");

        string[] lines = text[(begin + ArmorBegin.Length)..end].Split('\n');
        var body = new StringBuilder();
        bool inHeaders = true;
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (inHeaders)
            {
                if (line.Length == 0 || line.Contains(':', StringComparison.Ordinal)) continue;
                inHeaders = false;
            }
            if (line.Length == 0) continue;
            if (line.StartsWith('=') && line.Length == 5) break; // the CRC-24 line ends the data
            body.Append(line);
        }
        return Convert.FromBase64String(body.ToString());
    }

    /// <summary>
    /// The key ring setup may write, or <see cref="FormatException"/>: exactly one public key (tag 6, first) with its user ids
    /// (tag 13) and signatures (tag 2), and nothing else. A <c>signed-by</c> keyring trusts every key in it, so a second key behind
    /// the real one, from a proxy or a mirror, would sign a Release file apt then trusts (Security lens, Ruling 340 review).
    /// </summary>
    public static byte[] SinglePublicKey(byte[] key)
    {
        byte[] ring = Dearmor(key);
        var packets = Packets(ring);
        if (packets.Count == 0 || packets[0].Tag != PublicKeyPacketTag) throw new FormatException("the key ring does not start with a public key");
        int keys = packets.Count(p => p.Tag == PublicKeyPacketTag);
        if (keys != 1) throw new FormatException($"{keys} primary keys; setup writes exactly one");
        var other = packets.Where(p => p.Tag is not (PublicKeyPacketTag or UserIdPacketTag or SignaturePacketTag)).Select(p => p.Tag).ToList();
        if (other.Count > 0) throw new FormatException("packets of tag " + string.Join(",", other) + ", which setup does not write");
        return ring;
    }

    /// <summary>
    /// The primary key's v4 fingerprint, upper-case hex: SHA-1 over 0x99, the two-byte packet length and the public-key packet body
    /// (RFC 4880 section 12.2; SHA-1 is the fingerprint's definition, not a choice). Any other first packet or key version throws.
    /// </summary>
    public static string PrimaryFingerprint(byte[] key)
    {
        byte[] ring = Dearmor(key);
        var packets = Packets(ring);
        if (packets.Count == 0 || packets[0].Tag != PublicKeyPacketTag)
            throw new FormatException(packets.Count == 0 ? "not an OpenPGP packet" : $"the first packet is tag {packets[0].Tag}, not a public key");
        var (_, offset, length) = packets[0];
        if (length > 0xFFFF) throw new FormatException("a public key packet too long to fingerprint");
        if (ring[offset] != 4) throw new FormatException($"key version {ring[offset]}; only version 4 is checked");

        var hashed = new byte[3 + length];
        hashed[0] = 0x99;
        hashed[1] = (byte)(length >> 8);
        hashed[2] = (byte)(length & 0xFF);
        Array.Copy(ring, offset, hashed, 3, length);
        return Convert.ToHexString(SHA1.HashData(hashed));
    }

    /// <summary>Every packet of a binary key ring (RFC 4880 section 4.2), or <see cref="FormatException"/> on anything malformed.</summary>
    private static List<(int Tag, int Offset, int Length)> Packets(byte[] ring)
    {
        var packets = new List<(int, int, int)>();
        int at = 0;
        while (at < ring.Length)
        {
            if ((ring[at] & 0x80) == 0) throw new FormatException("not an OpenPGP packet");
            int tag, length, header;
            if ((ring[at] & 0x40) != 0)
            {
                tag = ring[at] & 0x3F;
                int first = Byte(ring, at + 1);
                if (first < 192) { length = first; header = 2; }
                else if (first < 224) { length = ((first - 192) << 8) + Byte(ring, at + 2) + 192; header = 3; }
                else if (first == 255) { length = (Byte(ring, at + 2) << 24) | (Byte(ring, at + 3) << 16) | (Byte(ring, at + 4) << 8) | Byte(ring, at + 5); header = 6; }
                else throw new FormatException("a partial-length packet");
            }
            else
            {
                tag = (ring[at] >> 2) & 0x0F;
                switch (ring[at] & 0x03)
                {
                    case 0: length = Byte(ring, at + 1); header = 2; break;
                    case 1: length = (Byte(ring, at + 1) << 8) | Byte(ring, at + 2); header = 3; break;
                    case 2: length = (Byte(ring, at + 1) << 24) | (Byte(ring, at + 2) << 16) | (Byte(ring, at + 3) << 8) | Byte(ring, at + 4); header = 5; break;
                    default: throw new FormatException("an indeterminate-length packet");
                }
            }
            if (length <= 0 || at + header + length > ring.Length) throw new FormatException("a truncated packet");
            packets.Add((tag, at + header, length));
            at += header + length;
        }
        return packets;
    }

    private static int Byte(byte[] ring, int index) =>
        index < ring.Length ? ring[index] : throw new FormatException("a truncated packet header");
}
