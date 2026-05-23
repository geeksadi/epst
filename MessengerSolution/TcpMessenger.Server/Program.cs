using System.Net;
using System.Net.Sockets;
using System.Text;

const int    Port    = 5000;
const string LogFile = "server.log";

var clients  = new Dictionary<string, TcpClient>();
var lockObj  = new object();

// ── Logging ───────────────────────────────────────────────────────────────────

void Log(string message, ConsoleColor color = ConsoleColor.White)
{
    string ts   = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
    string line = $"[{ts}] {message}";

    lock (lockObj)
    {
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.Write($"[{DateTime.Now:HH:mm:ss}] ");
        Console.ForegroundColor = color;
        Console.WriteLine(message);
        Console.ResetColor();

        File.AppendAllText(LogFile, line + Environment.NewLine);
    }
}

// ── Network helpers ───────────────────────────────────────────────────────────

async Task SendAsync(TcpClient client, string message)
{
    try
    {
        byte[] data = Encoding.UTF8.GetBytes(message + "\n");
        await client.GetStream().WriteAsync(data);
    }
    catch { }
}

async Task BroadcastAsync(string message, string? excludeNick = null)
{
    List<KeyValuePair<string, TcpClient>> targets;
    lock (lockObj)
        targets = clients.Where(c => c.Key != excludeNick).ToList();

    foreach (var c in targets)
        await SendAsync(c.Value, message);
}

// ── Client handler ────────────────────────────────────────────────────────────

async Task HandleClientAsync(TcpClient tcp)
{
    string endpoint = tcp.Client.RemoteEndPoint?.ToString() ?? "unknown";
    string? nick    = null;

    try
    {
        var stream = tcp.GetStream();
        var buffer = new byte[4096];
        var sb     = new StringBuilder();

        await SendAsync(tcp, "[SERVER] Ласкаво просимо! Введіть ваш нік:");

        while (true)
        {
            int n = await stream.ReadAsync(buffer);
            if (n == 0) break;

            sb.Append(Encoding.UTF8.GetString(buffer, 0, n));
            string data = sb.ToString();
            int    nl;

            while ((nl = data.IndexOf('\n')) >= 0)
            {
                string line = data[..nl].TrimEnd('\r').Trim();
                data = data[(nl + 1)..];

                if (string.IsNullOrEmpty(line)) continue;

                // ── Registration ──────────────────────────────────────────
                if (nick is null)
                {
                    bool taken;
                    lock (lockObj) taken = clients.ContainsKey(line);

                    if (taken)
                    {
                        await SendAsync(tcp, "[SERVER] Цей нік вже зайнятий. Введіть інший:");
                        continue;
                    }

                    nick = line;
                    lock (lockObj) clients[nick] = tcp;

                    Log($"[+] {nick} підключився ({endpoint})", ConsoleColor.Green);
                    await SendAsync(tcp, $"[SERVER] Привіт, {nick}! Команди: /pm <нік> <текст>  /users  /exit");
                    await BroadcastAsync($"[SERVER] {nick} увійшов у чат", excludeNick: nick);
                    continue;
                }

                // ── Commands ──────────────────────────────────────────────
                if (line == "/exit")
                {
                    await SendAsync(tcp, "[SERVER] До побачення!");
                    return;
                }

                if (line == "/users")
                {
                    string[] nicks;
                    lock (lockObj) nicks = clients.Keys.ToArray();
                    await SendAsync(tcp, $"[SERVER] Онлайн ({nicks.Length}): {string.Join(", ", nicks)}");
                    continue;
                }

                if (line.StartsWith("/pm "))
                {
                    var parts = line.Split(' ', 3);
                    if (parts.Length < 3)
                    {
                        await SendAsync(tcp, "[SERVER] Використання: /pm <нік> <повідомлення>");
                        continue;
                    }

                    string toNick = parts[1];
                    string pmText = parts[2];

                    TcpClient? target;
                    lock (lockObj) clients.TryGetValue(toNick, out target);

                    if (target is null)
                    {
                        await SendAsync(tcp, $"[SERVER] Користувач '{toNick}' не знайдений.");
                        continue;
                    }

                    Log($"[PM] {nick} → {toNick}: {pmText}", ConsoleColor.Magenta);
                    await SendAsync(target, $"[PM] [{DateTime.Now:HH:mm}] {nick} → вам: {pmText}");
                    await SendAsync(tcp,    $"[PM] [{DateTime.Now:HH:mm}] ви → {toNick}: {pmText}");
                    continue;
                }

                // ── Broadcast message ─────────────────────────────────────
                Log($"[MSG] {nick}: {line}", ConsoleColor.Cyan);
                await BroadcastAsync($"[{DateTime.Now:HH:mm}] {nick}: {line}", excludeNick: nick);
            }

            sb.Clear();
            sb.Append(data);
        }
    }
    catch { }
    finally
    {
        if (nick is not null)
        {
            lock (lockObj) clients.Remove(nick);
            Log($"[-] {nick} відключився", ConsoleColor.Yellow);
            await BroadcastAsync($"[SERVER] {nick} покинув чат");
        }
        tcp.Close();
    }
}

// ── Entry point ───────────────────────────────────────────────────────────────

Console.OutputEncoding = Encoding.UTF8;
Console.ForegroundColor = ConsoleColor.Cyan;
Console.WriteLine("╔══════════════════════════════════════╗");
Console.WriteLine("║     TCP MESSENGER  —  SERVER         ║");
Console.WriteLine("╚══════════════════════════════════════╝");
Console.ResetColor();

Log($"Сервер запущено на порту {Port}", ConsoleColor.White);
Log($"Лог зберігається у: {LogFile}",   ConsoleColor.DarkGray);
Log("Ctrl+C для зупинки",               ConsoleColor.DarkGray);
Console.WriteLine();

var listener = new TcpListener(IPAddress.Any, Port);
listener.Start();

while (true)
{
    var tcp = await listener.AcceptTcpClientAsync();
    _ = Task.Run(() => HandleClientAsync(tcp));
}
