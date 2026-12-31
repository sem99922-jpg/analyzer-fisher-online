using System.Collections.Concurrent;
using System.Text;
using SharpPcap;

const int port = args.Length > 0 && int.TryParse(args[0], out var p) ? p : 9205;
var devices = CaptureDeviceList.Instance;
var stats = new ConcurrentDictionary<string, Stats>();
var errors = new ConcurrentQueue<string>();
var opened = new List<ICaptureDevice>();
using var stop = new CancellationTokenSource();

Console.OutputEncoding = Encoding.UTF8;
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
Console.WriteLine("Fisher Online — проверка сетевого перехвата");
Console.WriteLine("Контрольный порт: " + port + " (дополнительно показываются остальные TCP/UDP порты)");
Console.WriteLine("Адаптеров Npcap: " + devices.Count);
Console.WriteLine("Запуск от имени администратора. Ctrl+C — завершить и сохранить отчёт.\n");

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
                Interlocked.Increment(ref s.All);
                if (TryGetTcpUdpPorts(packet.Data, (int)packet.LinkLayerType, out int src, out int dst, out byte proto))
                {
                    string pair = (proto == 6 ? "TCP " : "UDP ") + src + " → " + dst;
                    s.Pairs.AddOrUpdate(pair, 1, (_, value) => value + 1);
                    if (src == port || dst == port)
                    {
                        Interlocked.Increment(ref s.Game);
                        if (proto == 6) Interlocked.Increment(ref s.Tcp);
                        else Interlocked.Increment(ref s.Udp);
                    }
                }
            }
            catch { Interlocked.Increment(ref s.Errors); }
        };
        d.Open(DeviceModes.Promiscuous, 1000);
        d.Filter = "tcp or udp";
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

Console.WriteLine("\nЗапустите Fisher Online на сервере «Рэйн» и поиграйте 1–2 минуты.");
Console.WriteLine("Если проверяете VPN, включите его на части теста, затем выключите.");
Console.WriteLine("Окно не закрывайте до окончания проверки.\n");

try
{
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
    while (await timer.WaitForNextTickAsync(stop.Token))
    {
        Console.Clear();
        Console.WriteLine("Fisher Online — сетевой тест | порт " + port + " | " + DateTime.Now.ToString("HH:mm:ss"));
        Console.WriteLine("Всего = пакеты на адаптере; порт " + port + " = пакеты, совпавшие с контрольным портом.\n");
        foreach (var kv in stats.OrderBy(x => x.Key))
        {
            var s = kv.Value;
            Console.WriteLine(s.Description);
            Console.WriteLine("  Всего: " + s.All + " | Порт " + port + ": " + s.Game + " | TCP: " + s.Tcp + " | UDP: " + s.Udp + " | Ошибок: " + s.Errors);
            foreach (var pair in s.Pairs.OrderByDescending(x => x.Value).Take(5))
                Console.WriteLine("    " + pair.Key + "  [" + pair.Value + "]");
        }
        if (!errors.IsEmpty)
        {
            Console.WriteLine("\nОшибки открытия адаптеров:");
            foreach (var error in errors) Console.WriteLine("  " + error);
        }
        Console.WriteLine("\nCtrl+C — завершить и сохранить rain-network-test.txt.");
    }
}
catch (OperationCanceledException) { }

foreach (var d in opened)
{
    try { d.StopCapture(); d.Close(); } catch { }
}

var report = new StringBuilder();
report.AppendLine("Fisher Online network probe");
report.AppendLine("Date: " + DateTime.Now.ToString("O"));
report.AppendLine("Control port: " + port);
foreach (var kv in stats.OrderBy(x => x.Key))
{
    var s = kv.Value;
    report.AppendLine("\nADAPTER: " + s.Description + " [" + kv.Key + "]");
    report.AppendLine("ALL=" + s.All + "; PORT_MATCH=" + s.Game + "; TCP=" + s.Tcp + "; UDP=" + s.Udp + "; ERRORS=" + s.Errors);
    foreach (var pair in s.Pairs.OrderByDescending(x => x.Value))
        report.AppendLine(pair.Key + " = " + pair.Value);
}
foreach (var error in errors) report.AppendLine("OPEN_ERROR: " + error);
string reportPath = Path.Combine(AppContext.BaseDirectory, "rain-network-test.txt");
File.WriteAllText(reportPath, report.ToString(), new UTF8Encoding(true));
Console.WriteLine("\nОтчёт сохранён: " + reportPath);
Console.WriteLine("Адаптеров открыто: " + opened.Count + " из " + devices.Count);
Console.WriteLine("Нажмите Enter для закрытия.");
Console.ReadLine();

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
    public ConcurrentDictionary<string, long> Pairs { get; } = new();
}
