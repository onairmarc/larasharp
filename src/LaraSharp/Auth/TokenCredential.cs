using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace LaraSharp.Auth;

internal sealed class TokenCredential(string secret)
{
    private const int SecretHexLength = 64;
    private const char Separator = '|';

    internal static TokenCredential Generate(string prefix)
        => new(prefix + RandomNumberGenerator.GetHexString(SecretHexLength));

    internal string ForToken(long id)
        => FormattableString.Invariant($"{id}{Separator}{secret}");

    internal static (long Id, TokenCredential Credential)? Parse(string value)
    {
        var separator = value.IndexOf(Separator);

        if (separator <= 0 || separator == value.Length - 1 || value[0] == '0')
        {
            return null;
        }

        var digits = value.AsSpan(0, separator);

        if (digits.ContainsAnyExceptInRange('0', '9') || !long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return null;
        }

        return (id, new TokenCredential(value[(separator + 1)..]));
    }

    internal string Hash()
        => Convert.ToHexStringLower(Digest());

    internal bool Matches(string hash)
    {
        Span<byte> expected = stackalloc byte[SHA256.HashSizeInBytes];

        return hash.Length == PersonalAccessToken.HashLength &&
               Convert.FromHexString(hash, expected, out _, out _) == OperationStatus.Done &&
               CryptographicOperations.FixedTimeEquals(expected, Digest());
    }

    private byte[] Digest()
        => SHA256.HashData(Encoding.UTF8.GetBytes(secret));
}