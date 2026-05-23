using System.Net.Sockets;
using System.Text;

const string Host = "127.0.0.1";
const int    Port = 5000;

Console.OutputEncoding = Encoding.UTF8;
Console.ForegroundColor = ConsoleColor.Cyan;
Console.WriteLine("╔══════════════════════════════════════╗");
Console.WriteLine("║     TCP MESSENGER  —  CLIENT         ║");
Console.WriteLine("╚══════════════════════════════════════╝");
Console.ResetColor();
Console.WriteLine($"Підключення до {Host}:{Port}...");

var tcp = new TcpClient();

try
{
    await tcp.ConnectAsync(Host, Port);
}
catch (Exception ex)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"Помилка підключення: {ex.Message}");
    Console.WriteLine("Переконайтесь, що сервер запущено.");
    Console.ResetColor();
    return;
}

Console.ForegroundColor = ConsoleColor.Green;
Console.WriteLine("З'єднання встановлено!");
Console.ResetColor();
Console.WriteLine("Команди: /pm <нік> <текст>  /users  /exit");
Console.WriteLine();

var stream  = tcp.GetStream();
var running = true;

// ── Background receive loop ───────────────────────────────────────────────────

var receiveTask = Task.Run(async () =>
{
    var buffer = new byte[4096];
    var sb     = new StringBuilder();

    try
    {
        while (running)
        {
            int n = await stream.ReadAsync(buffer);
            if (n == 0) break;

            sb.Append(Encoding.UTF8.GetString(buffer, 0, n));
            string data = sb.ToString();
            int    nl;

            while ((nl = data.IndexOf('\n')) >= 0)
            {
                string line = data[..nl].TrimEnd('\r');
                data = data[(nl + 1)..];
                PrintMessage(line);
            }

            sb.Clear();
            sb.Append(data);
        }
    }
    catch { }

    running = false;
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("\nЗ'єднання розірвано.");
    Console.ResetColor();
});

// ── Main send loop ────────────────────────────────────────────────────────────

while (running)
{
    string? input = await Task.Run(() =>
    {
        try { return Console.ReadLine(); }
        catch { return null; }
    });

    if (input is null || !running) break;

    string line = input.Trim();
    if (string.IsNullOrEmpty(line)) continue;

    try
    {
        byte[] data = Encoding.UTF8.GetBytes(line + "\n");
        await stream.WriteAsync(data);
    }
    catch { break; }

    if (line.Equals("/exit", StringComparison.OrdinalIgnoreCase)) break;
}

running = false;
tcp.Close();
Console.ForegroundColor = ConsoleColor.DarkGray;
Console.WriteLine("Вихід з чату.");
Console.ResetColor();

// ── Helpers ───────────────────────────────────────────────────────────────────

static void PrintMessage(string line)
{
    try
    {
        Console.SetCursorPosition(0, Console.CursorTop);
        Console.Write(new string(' ', Console.WindowWidth));
        Console.SetCursorPosition(0, Console.CursorTop);
    }
    catch { }

    if (line.StartsWith("[SERVER]"))
        Console.ForegroundColor = ConsoleColor.Yellow;
    else if (line.StartsWith("[PM]"))
        Console.ForegroundColor = ConsoleColor.Magenta;
    else if (line.StartsWith("[ERR]"))
        Console.ForegroundColor = ConsoleColor.Red;
    else
        Console.ForegroundColor = ConsoleColor.Cyan;

    Console.WriteLine(line);
    Console.ResetColor();
}
