using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using SinifYonetim.Shared;

namespace SinifYonetim.TeacherServer.Services;

public sealed class LanDiscoveryService : BackgroundService
{
    private readonly ConfigStore _configStore;
    private readonly ILogger<LanDiscoveryService> _logger;

    public LanDiscoveryService(ConfigStore configStore, ILogger<LanDiscoveryService> logger)
    {
        _configStore = configStore;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        UdpClient? udp = null;
        try
        {
            udp = new UdpClient();
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, ProtocolConstants.DiscoveryUdpPort));
            _logger.LogInformation("LAN UDP keşif servisi {Port} portunda başlatıldı.", ProtocolConstants.DiscoveryUdpPort);

            while (!stoppingToken.IsCancellationRequested)
            {
                var result = await udp.ReceiveAsync(stoppingToken);
                var text = Encoding.UTF8.GetString(result.Buffer).Trim();
                if (!string.Equals(text, ProtocolConstants.DiscoveryMagicRequest, StringComparison.Ordinal))
                    continue;

                var cfg = _configStore.GetSnapshot();
                var response = $"{ProtocolConstants.DiscoveryMagicResponsePrefix}{cfg.ServerName}|{cfg.Port}";
                var responseBytes = Encoding.UTF8.GetBytes(response);
                await udp.SendAsync(responseBytes, responseBytes.Length, result.RemoteEndPoint);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "LAN UDP keşif servisi başlatılamadı (port meşgul olabilir).");
        }
        finally
        {
            udp?.Dispose();
        }
    }

    public static List<string> GetLocalIPv4Addresses()
    {
        var list = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up)
                    continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;

                var desc = ni.Description;
                if (desc.Contains("Virtual", StringComparison.OrdinalIgnoreCase) &&
                    desc.Contains("Loopback", StringComparison.OrdinalIgnoreCase))
                    continue;

                var props = ni.GetIPProperties();
                foreach (var ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !IPAddress.IsLoopback(ua.Address))
                    {
                        var ip = ua.Address.ToString();
                        if (!ip.StartsWith("169.254.", StringComparison.Ordinal))
                            list.Add(ip);
                    }
                }
            }
        }
        catch
        {
            // Fallback
        }

        if (list.Count == 0)
            list.Add("127.0.0.1");

        return list.Distinct().ToList();
    }
}
