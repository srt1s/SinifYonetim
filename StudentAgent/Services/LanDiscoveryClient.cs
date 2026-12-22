using System.Net;
using System.Net.Sockets;
using System.Text;
using SinifYonetim.Shared;

namespace SinifYonetim.StudentAgent.Services;

public sealed record DiscoveredTeacher(string Host, int Port, string ServerName);

public static class LanDiscoveryClient
{
    public static async Task<DiscoveredTeacher?> DiscoverAsync(CancellationToken ct, int timeoutMs = 1800)
    {
        try
        {
            using var udp = new UdpClient();
            udp.EnableBroadcast = true;
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));

            var payload = Encoding.UTF8.GetBytes(ProtocolConstants.DiscoveryMagicRequest);

            // Send broadcast to LAN and also loopback (for same-machine testing)
            try
            {
                await udp.SendAsync(payload, payload.Length, new IPEndPoint(IPAddress.Broadcast, ProtocolConstants.DiscoveryUdpPort));
            }
            catch { }

            try
            {
                await udp.SendAsync(payload, payload.Length, new IPEndPoint(IPAddress.Loopback, ProtocolConstants.DiscoveryUdpPort));
            }
            catch { }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeoutMs);

            var res = await udp.ReceiveAsync(timeoutCts.Token);
            var text = Encoding.UTF8.GetString(res.Buffer).Trim();
            if (text.StartsWith(ProtocolConstants.DiscoveryMagicResponsePrefix, StringComparison.Ordinal))
            {
                var rest = text[ProtocolConstants.DiscoveryMagicResponsePrefix.Length..];
                var parts = rest.Split('|');
                var serverName = parts.Length > 0 ? parts[0] : "Öğretmen";
                var port = parts.Length > 1 && int.TryParse(parts[1], out var p) ? p : ProtocolConstants.DefaultPort;
                var host = res.RemoteEndPoint.Address.MapToIPv4().ToString();
                return new DiscoveredTeacher(host, port, serverName);
            }
        }
        catch
        {
            // Timeout or network unavailable
        }

        return null;
    }
}
