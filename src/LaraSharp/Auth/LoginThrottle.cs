using System.Net;
using System.Threading.RateLimiting;

namespace LaraSharp.Auth;

internal sealed class LoginThrottle : IDisposable
{
    private readonly PartitionedRateLimiter<(string, IPAddress?)> _limiter =
        PartitionedRateLimiter.Create<(string, IPAddress?), (string, IPAddress?)>(key =>
            RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1)
            }));

    public bool TryAcquire(string email, IPAddress? address)
    {
        if (address?.IsIPv4MappedToIPv6 == true)
        {
            address = address.MapToIPv4();
        }

        if (address?.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
        {
            var bytes = address.GetAddressBytes();
            bytes.AsSpan(8).Clear();
            address = new IPAddress(bytes);
        }

        using var lease = _limiter.AttemptAcquire((email, address));

        return lease.IsAcquired;
    }

    public void Dispose()
        => _limiter.Dispose();
}