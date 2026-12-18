using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;

namespace DayByDay.Integrations;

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
                text.RemoveAt(text.Count - 1);
            else if (!char.IsControl(key.KeyChar))
                text.Add(key.KeyChar);
        }
        throw new ProviderError("invalid_input");
    }

    private static void Confirm(string label)
    {
        if (Prompt(label + " Digite SIM para continuar.") != "SIM")
            throw new OperationCanceledException();
    }

    private static int Pick(string[] list)
    {
        for (int i = 0; i < list.Length; i++)
        {
            var title = list[i];
            Console.WriteLine($"{i + 1}. {JsonSerializer.Serialize(title[..Math.Min(title.Length, 100)])}");
        }
        return int.TryParse(Prompt("Escolha o número."), out int n) && n >= 1 && n <= list.Length
            ? n - 1 : throw new ProviderError("invalid_selection");
    }

    private static string Home => Environment.GetEnvironmentVariable("DAY_HOME") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share", "daybyday");

    private static async Task CalendarsAsync(string provider, string action, HttpClient http, CancellationToken ct)
    {
        CalendarSource[] sources;
        Func<string, Task<CalendarDelta>> fetch;
        if (provider == "google")
        {
            var login = new Authorization(AccountProvider.Google, Prompt("Client ID de aplicativo para computador"), TimeProvider.System);
            string secret = Secret("Client secret do registro de computador (opcional)");
            var google = new GoogleCalendar(http, await login.LoginAsync(http, default, secret, null, ct));
            sources = await google.ListAsync(ct);
            fetch = id => google.FetchAsync(id, null, ct);
        }
        else
        {
            var apple = new AppleCalendar(http, Secret("E-mail da Conta Apple"), Secret("Senha específica de app, nunca a principal"));
            sources = await apple.ListAsync(ct);
            fetch = id => apple.FetchAsync(id, ct);
        }
        Console.WriteLine($"Calendários disponíveis para leitura — {sources.Length}");
        if (action != "read")
            return;
        var selected = sources[Pick(sources.Select(c => c.Title).ToArray())];
        var result = await fetch(selected.Id);
        Console.WriteLine($"Registros lidos em memória — {result.Events.Count}. Nenhuma alteração no calendário.");
    }

    private static async Task DriveAsync(string action, HttpClient http, CancellationToken ct)
    {
        bool upload = action == "upload";
        var id = action == "check" ? Guid.Empty : Guid.Parse(Prompt("ID da cópia finalizada"));
        BackupPair? pair = upload ? await BackupPair.OpenAsync(Home, id, ct) : null;
        var signer = action == "download" ? await BackupPair.ReadKitSignerAsync(
            Prompt("Diretório absoluto do kit original de recuperação"), ct) : null;
        Confirm(upload ? "Files.ReadWrite permite ler e alterar todos os seus arquivos pessoais no OneDrive."
            : "Files.Read permite ler todos os seus arquivos pessoais no OneDrive.");
        var login = new Authorization(upload ? AccountProvider.OneDrive : AccountProvider.OneDriveRead,
            Prompt("ID do aplicativo público no Microsoft Entra"), TimeProvider.System);
        var drive = new OneDrive(http, await login.LoginAsync(http, default, null, null, ct), TimeProvider.System);
        var target = await drive.ResolveAsync(ct);
        string masked = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(target.OwnerId)))[..10];
        Console.WriteLine($"Conta pessoal #{masked}, pasta /{Destination.Path} encontrada.");
        if (signer != null)
        {
            Confirm("Baixar o par cifrado para uma pasta temporária local privada?");
            var download = await drive.RecoverAsync(target, id, signer, ct);
            var path = await download.StageAsync(ct);
            Console.WriteLine($"Assinatura e hash válidos. Origem para o ensaio de restauração (--from) {path}");
            return;
        }
        if (pair == null)
            return;
        Confirm("Enviar a cópia cifrada e o manifesto para essa pasta?");
        await drive.UploadAsync(target, pair, ct);
        Console.WriteLine("Conteúdo remoto verificado.");
    }

    private static async Task ChatAsync(string action, HttpClient http, CancellationToken ct)
    {
        if (!File.Exists(Path.Combine(Home, "config.json")))
            throw new ProviderError("setup_required");
        using var state = new ChatStore(Home);
        var profile = await state.OpenAsync(Secret("Frase exclusiva do cadastro local do ChatGPT (mínimo de 16 caracteres)"));
        if (profile.Last is { } receipt)
            Console.WriteLine($"Última tentativa {receipt.Attempt:D} — {receipt.StartedUtc:u} — {receipt.State} — tokens informados {receipt.Tokens?.ToString() ?? "?"}");
        else
            Console.WriteLine("Sem tentativas de inferência.");
        if (action == "status")
            return;
        var login = new Authorization(AccountProvider.ChatGpt, profile.Client, TimeProvider.System);
        var grant = await login.LoginAsync(http, profile.HostId, null, profile.Subject, ct);
        try
        {
            profile.Client = grant.Client;
            profile.Subject = grant.Subject;
            await state.SaveAsync(profile);
            var plan = new ChatPlan(http, grant, TimeProvider.System);
            var models = await plan.CatalogAsync(ct);
            var names = models.Select(m => $"{m.Id}, esforço {m.Effort ?? "não verificado"} • {m.Title}").ToArray();
            if (action == "check")
            {
                foreach (var name in names)
                    Console.WriteLine(JsonSerializer.Serialize(name));
                Console.WriteLine($"Catálogo recebido, {names.Length} modelos. Nenhuma inferência.");
                return;
            }
            var model = models[Pick(names)];
            Console.WriteLine($"Modelo {model.Id}, esforço {model.Effort ?? "não verificado"}");
            Console.WriteLine("Prévia do teste sintético — " + ChatPlan.Fixture);
            Confirm("Uma nova revisão pode consumir cota ou créditos do ChatGPT. Confira o uso antes de enviar.");
            var order = await plan.SuggestAsync(model, profile, () => state.SaveAsync(profile), ct);
            Console.WriteLine($"Ordem sugerida — {string.Join(", ", order)}. Nenhuma tarefa alterada.");
        }
        finally
        {
            using var close = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                await Authorization.RevokeAsync(http, grant, close.Token);
            }
            catch { Console.Error.WriteLine("Revogação remota não confirmada. Revise as conexões no ChatGPT."); }
        }
    }

    private static async Task<int> Main(string[] args)
    {
        if (args is not (["chatgpt", "check" or "suggest" or "status"] or
            ["google" or "icloud", "check" or "read"] or ["onedrive", "check" or "upload" or "download"]))
        {
            Console.WriteLine("chatgpt check|suggest|status • google check|read • icloud check|read • onedrive check|upload|download");
            return args is ["--help"] ? 0 : 2;
        }
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            Console.Error.WriteLine("Abra em terminal interativo.");
            return 2;
        }
        using var http = ProviderHttp.Create();
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
        try
        {
            switch (args[0])
            {
                case "chatgpt":
                    await ChatAsync(args[1], http, stop.Token);
                    break;
                case "onedrive":
                    await DriveAsync(args[1], http, stop.Token);
                    break;
                default:
                    await CalendarsAsync(args[0], args[1], http, stop.Token);
                    break;
            }
            return 0;
        }
        catch (Exception error)
        {
            // Do not print exception text or paths from the network, callback, filesystem or token library.
            Console.Error.WriteLine(error switch
            {
                ProviderError e => e.Message,
                SocketException => "callback_unavailable",
                HttpRequestException => "network_error",
                OperationCanceledException => "cancelled",
                CryptographicException => "invalid_key",
                IOException => "storage_error",
                _ => "configuration_or_protocol_error"
            });
            return 1;
        }
    }
}
