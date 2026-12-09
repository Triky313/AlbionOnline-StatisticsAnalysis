using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace StatisticsAnalysisTool.Aodp;

/// <summary>
/// Proof-of-work solver compatible with the albiondata-client (client/uploader_http_pow.go).
/// The challenge is sha256("aod^" + randomHex + "^" + key); the bits of the ASCII characters
/// of its lowercase hex digest must start with the wanted bit string.
/// </summary>
public static class AodpPow
{
    private const string Prefix = "aod^";
    private const string Separator = "^";

    public static string Solve(string key, string wanted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(wanted);

        var randomBytes = new byte[16];
        var attempts = 0;
        cancellationToken.ThrowIfCancellationRequested();
        while (true)
        {
            if ((++attempts & 0x3FF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            RandomNumberGenerator.Fill(randomBytes);
            var candidate = Convert.ToHexStringLower(randomBytes);
            if (IsSolution(key, wanted, candidate))
            {
                return candidate;
            }
        }
    }

    public static bool IsSolution(string key, string wanted, string solution)
    {
        if (key == null || wanted == null || solution == null)
        {
            return false;
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(Prefix + solution + Separator + key));
        var hexDigest = Convert.ToHexStringLower(hash);

        if (wanted.Length > hexDigest.Length * 8)
        {
            return false;
        }

        for (var bitIndex = 0; bitIndex < wanted.Length; bitIndex++)
        {
            var character = hexDigest[bitIndex / 8];
            var bit = (character >> (7 - (bitIndex % 8))) & 1;
            var expected = wanted[bitIndex];
            if ((bit == 1 && expected != '1') || (bit == 0 && expected != '0'))
            {
                return false;
            }
        }

        return true;
    }
}
