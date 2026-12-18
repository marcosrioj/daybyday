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

    private static void Confirm(string label)
    {
        if (Prompt(label + " Type YES to continue.") != "YES")
        {
            throw new OperationCanceledException();
        }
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

    private static string Home =>
        Environment.GetEnvironmentVariable("DAY_HOME")
        ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".local",
            "share",
            "daybyday"
        );

    private static async Task CalendarsAsync(string action, HttpClient http, CancellationToken ct)
    {
        var login = new Authorization(
            AccountProvider.Google,
            Prompt("Desktop app client ID"),
            TimeProvider.System
        );
        string secret = Secret("Desktop app client secret (optional)");
        var google = new GoogleCalendar(http, await login.LoginAsync(http, default, secret, null, ct));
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

    private static async Task ChatAsync(string action, HttpClient http, CancellationToken ct)
    {
        if (!File.Exists(Path.Combine(Home, "config.json")))
        {
            throw new ProviderError("setup_required");
        }

        using var state = new ChatStore(Home);
        var profile = await state.OpenAsync();
        if (profile.Last is { } receipt)
        {
            Console.WriteLine(
                $"Last attempt {receipt.Attempt:D} — {receipt.StartedUtc:u} — {receipt.State} — reported tokens {receipt.Tokens?.ToString() ?? "?"}"
            );
        }
        else
        {
            Console.WriteLine("No inference attempts recorded.");
        }

        if (action == "status")
        {
            return;
        }

        var login = new Authorization(AccountProvider.ChatGpt, profile.Client, TimeProvider.System);
        var grant = await login.LoginAsync(http, profile.HostId, null, profile.Subject, ct);
        try
        {
            profile.Client = grant.Client;
            profile.Subject = grant.Subject;
            await state.SaveAsync(profile);
            var plan = new ChatPlan(http, grant, TimeProvider.System);
            var models = await plan.CatalogAsync(ct);
            var names = models
                .Select(m => $"{m.Id}, reasoning effort {m.Effort ?? "unverified"} • {m.Title}")
                .ToArray();
            if (action == "check")
            {
                foreach (var name in names)
                {
                    Console.WriteLine(JsonSerializer.Serialize(name));
                }

                Console.WriteLine(
                    $"Received {names.Length} models from the catalogue. No inference requested."
                );
                return;
            }
            var model = models[Pick(names)];
            Console.WriteLine($"Model {model.Id}, reasoning effort {model.Effort ?? "unverified"}");
            Console.WriteLine("Synthetic test preview — " + ChatPlan.Fixture);
            Confirm("This request may use ChatGPT quota or credits. Check your usage before submitting.");
            var order = await plan.SuggestAsync(model, profile, () => state.SaveAsync(profile), ct);
            Console.WriteLine($"Suggested order — {string.Join(", ", order)}. No tasks changed.");
        }
        finally
        {
            using var close = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                await Authorization.RevokeAsync(http, grant, close.Token);
            }
            catch
            {
                Console.Error.WriteLine(
                    "Could not confirm remote revocation. Review your connections in ChatGPT."
                );
            }
        }
    }

    private static async Task<int> Main(string[] args)
    {
        if (args is not (["chatgpt", "check" or "suggest" or "status"] or ["google", "check" or "read"]))
        {
            Console.WriteLine("chatgpt check|suggest|status • google check|read");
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
            switch (args[0])
            {
                case "chatgpt":
                    await ChatAsync(args[1], http, stop.Token);
                    break;
                default:
                    await CalendarsAsync(args[1], http, stop.Token);
                    break;
            }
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
