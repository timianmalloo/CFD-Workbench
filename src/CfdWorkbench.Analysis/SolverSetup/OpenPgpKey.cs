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
    /// The primary key's v4 fingerprint, upper-case hex: SHA-1 over 0x99, the two-byte packet length and the public-key packet body
    /// (RFC 4880 section 12.2; SHA-1 is the fingerprint's definition, not a choice). Any other first packet or key version throws.
    /// </summary>
    public static string PrimaryFingerprint(byte[] key)
    {
        byte[] ring = Dearmor(key);
        if (ring.Length < 2 || (ring[0] & 0x80) == 0) throw new FormatException("not an OpenPGP packet");

        int tag, length, offset;
        if ((ring[0] & 0x40) != 0)
        {
            tag = ring[0] & 0x3F;
            int first = ring[1];
            if (first < 192) { length = first; offset = 2; }
            else if (first < 224) { length = ((first - 192) << 8) + ring[2] + 192; offset = 3; }
            else if (first == 255) { length = (ring[2] << 24) | (ring[3] << 16) | (ring[4] << 8) | ring[5]; offset = 6; }
            else throw new FormatException("a partial-length key packet");
        }
        else
        {
            tag = (ring[0] >> 2) & 0x0F;
            switch (ring[0] & 0x03)
            {
                case 0: length = ring[1]; offset = 2; break;
                case 1: length = (ring[1] << 8) | ring[2]; offset = 3; break;
                case 2: length = (ring[1] << 24) | (ring[2] << 16) | (ring[3] << 8) | ring[4]; offset = 5; break;
                default: throw new FormatException("an indeterminate-length key packet");
            }
        }

        if (tag != PublicKeyPacketTag) throw new FormatException($"the first packet is tag {tag}, not a public key");
        if (length <= 0 || length > 0xFFFF || offset + length > ring.Length) throw new FormatException("a truncated public key packet");
        if (ring[offset] != 4) throw new FormatException($"key version {ring[offset]}; only version 4 is checked");

        var hashed = new byte[3 + length];
        hashed[0] = 0x99;
        hashed[1] = (byte)(length >> 8);
        hashed[2] = (byte)(length & 0xFF);
        Array.Copy(ring, offset, hashed, 3, length);
        return Convert.ToHexString(SHA1.HashData(hashed));
    }
}
