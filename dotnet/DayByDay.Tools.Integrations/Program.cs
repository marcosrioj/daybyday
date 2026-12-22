using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;

namespace DayByDay.Tools.Integrations;

internal static class Program
{
    private static string Prompt(string label)
    {
        Console.Write(label + " ");
        return Console.ReadLine()?.Trim() ?? throw new OperationCanceledException();
    }

    private static string Secret(string label)
    {
        Console.Write(label + " ");
        List<char> text = [];
        while (text.Count < 2048)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return new string(text.ToArray());
            }
            if (key.Key == ConsoleKey.Backspace && text.Count > 0)
            {
                text.RemoveAt(text.Count - 1);
            }
            else if (!char.IsControl(key.KeyChar))
            {
                text.Add(key.KeyChar);
            }
        }
        throw new ProviderError("invalid_input");
    }

    private static int Pick(string[] list)
    {
        for (int i = 0; i < list.Length; i++)
        {
            var title = list[i];
            Console.WriteLine($"{i + 1}. {JsonSerializer.Serialize(title[..Math.Min(title.Length, 100)])}");
        }
        return
            int.TryParse(Prompt("Enter the number of your choice."), out int n) && n >= 1 && n <= list.Length
            ? n - 1
            : throw new ProviderError("invalid_selection");
    }

    private static async Task CalendarsAsync(string action, HttpClient http, CancellationToken ct)
    {
        var login = new Authorization(Prompt("Desktop app client ID"), TimeProvider.System);
        string secret = Secret("Desktop app client secret (optional)");
        var google = new GoogleCalendar(http, await login.LoginAsync(http, secret, ct));
        var sources = await google.ListAsync(ct);
        Console.WriteLine($"{sources.Length} calendars available to read.");
        if (action != "read")
        {
            return;
        }

        var selected = sources[Pick(sources.Select(c => c.Title).ToArray())];
        var result = await google.FetchAsync(selected.Id, null, ct);
        Console.WriteLine($"Read {result.Events.Count} records into memory. The calendar is unchanged.");
    }

    private static async Task<int> Main(string[] args)
    {
        if (args is not ["google", "check" or "read"])
        {
            Console.WriteLine("google check|read");
            return args is ["--help"] ? 0 : 2;
        }
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            Console.Error.WriteLine("Run this command in an interactive terminal.");
            return 2;
        }
        using var http = ProviderHttp.Create();
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };
        try
        {
            await CalendarsAsync(args[1], http, stop.Token);
            return 0;
        }
        catch (Exception error)
        {
            // Do not print exception text or paths from the network, callback, filesystem or token library.
            Console.Error.WriteLine(
                error switch
                {
                    ProviderError e => e.Message,
                    SocketException => "callback_unavailable",
                    HttpRequestException => "network_error",
                    OperationCanceledException => "cancelled",
                    CryptographicException => "invalid_key",
                    IOException => "storage_error",
                    _ => "configuration_or_protocol_error",
                }
            );
            return 1;
        }
    }
}
