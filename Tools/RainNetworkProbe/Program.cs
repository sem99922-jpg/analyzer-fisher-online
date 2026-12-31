using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using SharpPcap;

const int port = args.Length > 0 && int.TryParse(args[0], out var p) ? p : 9205;
var devices = CaptureDeviceList.Instance;
var stats = new ConcurrentDictionary<string, Stats>();
var errors = new ConcurrentQueue<string>();
var opened = new List<ICaptureDevice>();

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine("Fisher Online — проверка сетевого перехвата");
Console.WriteLine("Порт проверки: " + port);
Console.WriteLine("Адаптеров Npcap: " + devices.Count);
Console.WriteLine("Запуск от имени администратора рекомендуется. Для выхода нажмите Ctrl+C.\n");

foreach (var d in devices)
{
    var s = stats.GetOrAdd(d.Name, _ => new Stats(d.Description ?? d.Name));
    try
    {
        d.OnPacketArrival += (_, e) =>
        {
            try
            {
                var packet = e.GetPacket();
                s.All++;
                if (TryGetTcpUdpPorts(packet.Data, (int)packet.LinkLayerType, out int src, out int dst, out byte proto))
                {
                    if (src == port || dst == port)
                    {
                        s.Game++;
                        if (proto == 6) s.Tcp++; else s.Udp++;
                        if (s.Endpoints.Count < 8)
                            s.Endpoints.TryAdd(src + " → " + dst, 0);
                    }
                }
            }
            catch { s.Errors++; }
        };
        d.Open(DeviceModes.Promiscuous, 1000);
        d.Filter = "tcp port " + port + " or udp port " + port;
        d.StartCapture();
        opened.Add(d);
        Console.WriteLine("[ЗАХВАТ] " + d.Description + " | " + d.Name);
    }
    catch (Exception ex)
    {
        errors.Enqueue((d.Description ?? d.Name) + ": " + ex.GetType().Name + " — " + ex.Message);
        try { d.Close(); } catch { }
    }
}

Console.WriteLine("\nИдёт проверка. Запустите Fisher Online на сервере «Рэйн» и оставайтесь в игре 1–2 минуты.");
Console.WriteLine("Включите/выключите VPN во время проверки, если хотите сравнить оба режима.\n");
using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
while (await timer.WaitForNextTickAsync())
{
    Console.Clear();
    Console.WriteLine("Fisher Online — сетевой тест | порт " + port + " | " + DateTime.Now.ToString("HH:mm:ss"));
    Console.WriteLine("Пакеты всего — любой трафик на интерфейсе; игровые — TCP/UDP с указанным портом.");
    Console.WriteLine();
    foreach (var kv in stats.OrderBy(x => x.Key))
    {
        var s = kv.Value;
        Console.WriteLine(s.Description);
        Console.WriteLine("  Всего: " + s.All + " | Игровых: " + s.Game + " | TCP: " + s.Tcp + " | UDP: " + s.Udp + " | Ошибок: " + s.Errors);
    }
    if (!errors.IsEmpty)
    {
        Console.WriteLine("\nОшибки открытия адаптеров:");
        foreach (var e in errors) Console.WriteLine("  " + e);
    }
    Console.WriteLine("\nПосле 1–2 минут нажмите Ctrl+C. Рядом с программой появится rain-network-test.txt.");
}

static bool TryGetTcpUdpPorts(byte[] b, int linkType, out int src, out int dst, out byte proto)
{
    src = dst = 0; proto = 0;
    int l3;
    if (linkType == 1)
    {
        if (b.Length < 14) return false;
        ushort type = (ushort)((b[12] << 8) | b[13]); l3 = 14;
        int guard = 0;
        while ((type == 0x8100 || type == 0x88A8 || type == 0x9100) && guard++ < 3)
        {
            if (b.Length < l3 + 4) return false;
            type = (ushort)((b[l3 + 2] << 8) | b[l3 + 3]); l3 += 4;
        }
        if (type != 0x0800 && type != 0x86DD) return false;
    }
    else if (linkType == 12 || linkType == 101 || linkType == 228 || linkType == 229) l3 = 0;
    else if (linkType == 0 || linkType == 108) l3 = 4;
    else return false;

    if (b.Length <= l3) return false;
    int version = b[l3] >> 4;
    int t;
    if (version == 4)
    {
        if (b.Length < l3 + 20) return false;
        int ihl = (b[l3] & 15) * 4;
        if (ihl < 20 || b.Length < l3 + ihl + 4) return false;
        proto = b[l3 + 9];
        if (proto != 6 && proto != 17) return false;
        t = l3 + ihl;
    }
    else if (version == 6)
    {
        if (b.Length < l3 + 44) return false;
        proto = b[l3 + 6];
        if (proto != 6 && proto != 17) return false;
        t = l3 + 40;
    }
    else return false;

    if (b.Length < t + 4) return false;
    src = (b[t] << 8) | b[t + 1];
    dst = (b[t + 2] << 8) | b[t + 3];
    return true;
}

sealed class Stats(string description)
{
    public string Description { get; } = description;
    public long All, Game, Tcp, Udp, Errors;
    public ConcurrentDictionary<string, byte> Endpoints { get; } = new();
}
