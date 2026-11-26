using System.Net;
using System.Net.Sockets;

namespace JoyReactor.Accordion.WebAPI.Http;

public static class PublicNetworkConnectCallback
{
    public static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
        if (addresses.Length == 0 || addresses.Any(address => !IsPublic(address)))
            throw new HttpRequestException($"Host {context.DnsEndPoint.Host} resolves to a non-public address");

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (IPAddress.IsLoopback(address))
            return false;

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            return bytes switch
            {
                [0, ..] => false,                                   // 0.0.0.0/8
                [10, ..] => false,                                  // 10.0.0.0/8
                [100, >= 64 and <= 127, ..] => false,               // 100.64.0.0/10
                [169, 254, ..] => false,                            // 169.254.0.0/16
                [172, >= 16 and <= 31, ..] => false,                // 172.16.0.0/12
                [192, 0, 0, _] => false,                            // 192.0.0.0/24
                [192, 0, 2, _] => false,                            // 192.0.2.0/24
                [192, 168, ..] => false,                            // 192.168.0.0/16
                [198, 18 or 19, ..] => false,                       // 198.18.0.0/15
                [198, 51, 100, _] => false,                         // 198.51.100.0/24
                [203, 0, 113, _] => false,                          // 203.0.113.0/24
                [>= 224, ..] => false,                              // multicast and reserved
                _ => true,
            };
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.Equals(IPAddress.IPv6None)
                || address.IsIPv6LinkLocal
                || address.IsIPv6SiteLocal
                || address.IsIPv6Multicast
                || address.IsIPv6UniqueLocal
                || address.IsIPv4MappedToIPv6)
                return false;

            var bytes = address.GetAddressBytes();
            return (bytes[0] & 0xE0) == 0x20;                       // 2000::/3 global unicast only
        }

        return false;
    }
}