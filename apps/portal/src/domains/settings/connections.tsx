import { Plug } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { ContextHint } from "../../shared/ui/controls";

export function Connections() {
  const { t } = useLocale();
  const options = [
    {
      name: "OneDrive",
      slug: "onedrive",
      doc: "onedrive",
      preparation: t(
        "Registre um aplicativo público para contas pessoais no Microsoft Entra. Configure o retorno http://127.0.0.1:1462/onedrive/callback. Verifique se Documents/Apps/daybyday já existe.",
        "Register a public client for personal accounts in Microsoft Entra. Set http://127.0.0.1:1462/onedrive/callback as its redirect URI. Check that Documents/Apps/daybyday already exists.",
      ),
      scope: t(
        "Files.Read dá acesso de leitura a todos os arquivos. Files.ReadWrite também permite alterar todos eles.",
        "Files.Read allows reading all files. Files.ReadWrite also allows changing all files.",
      ),
      login: t(
        "Confirme a permissão de leitura e informe o ID do aplicativo. Verifique o identificador mascarado e o caminho no terminal.",
        "Confirm read access and enter your application ID. Verify the masked identifier and path in the terminal.",
      ),
      follow: t(
        "Para enviar, finalize uma cópia em Backups, use upload e informe o UUID. Confira a pasta e a conta antes de autorizar. Use download na recuperação. Remova o acesso em Permissões de aplicativos da conta Microsoft.",
        "To upload, finish a local backup first, use upload and enter the UUID. Verify the folder and account before authorizing. Use download for recovery. Remove access under Microsoft account app permissions.",
      ),
      actions: ["upload", "download"],
    },
    {
      name: "Google Calendar",
      slug: "google",
      doc: "google-calendar",
      preparation: t(
        "Ative a Calendar API no Google Cloud, cadastre o usuário de teste e um cliente de computador. Retorno em http://127.0.0.1:1461/.",
        "Enable Calendar API in Google Cloud, register your test user and create a desktop client. Callback at http://127.0.0.1:1461/.",
      ),
      scope: "calendar.calendarlist.readonly · calendar.events.readonly",
      login: t(
        "Informe o ID e, se solicitado, o segredo do cliente no terminal. Autorize a leitura no navegador. Confira a contagem de calendários.",
        "Enter the ID and, if required, the client secret in the terminal. Authorize read access in the browser. Check the calendar count.",
      ),
      follow: t(
        "Para ler eventos, escolha um calendário pelo número. O resultado é uma contagem. Revogue o acesso nas conexões da Conta Google.",
        "Choose a calendar by number to read its events. The result is a count. Revoke access in Google Account connections.",
      ),
      actions: ["read"],
    },
    {
      name: "iCloud Calendar",
      slug: "icloud",
      doc: "icloud-calendar",
      preparation: t(
        "Com a autenticação de dois fatores ativa, crie uma senha específica para o DayByDay em account.apple.com.",
        "With two-factor authentication enabled, create an app-specific password for DayByDay at account.apple.com.",
      ),
      scope: t(
        "A ferramenta só faz leituras CalDAV. A senha específica pode conceder permissões mais amplas.",
        "The tool only reads CalDAV. The app-specific password may grant broader access.",
      ),
      login: t(
        "Use o e-mail e a senha específica no terminal. Nunca use a senha principal. Confira a contagem de calendários.",
        "Enter your email and app-specific password in the terminal. Never use your account password. Check the calendar count.",
      ),
      follow: t(
        "Escolha o calendário para contar os eventos. Em Senhas específicas de apps, revogue a senha DayByDay.",
        "Select a calendar to count its events. Revoke the DayByDay password under App-Specific Passwords.",
      ),
      actions: ["read"],
    },
    {
      name: "ChatGPT",
      slug: "chatgpt",
      doc: "chatgpt",
      preparation: t(
        "Use uma frase exclusiva para o cadastro local do ChatGPT. Confira se o plano permite o uso em aplicativos locais.",
        "Use a separate passphrase for the local ChatGPT profile. Verify that the plan supports local apps.",
      ),
      scope: t(
        "A consulta de modelos não inicia uma geração. A sugestão sintética pode consumir cota ou créditos.",
        "Listing models starts no generation. A test suggestion may use credits or quota.",
      ),
      login: t(
        "Autorize no navegador do sistema. Verifique o catálogo e o esforço de cada modelo. Se não houver permissão, pare.",
        "Authorize in the system browser. Review each model and its supported effort. Stop if permission is unavailable.",
      ),
      follow: t(
        "Consulte a atividade com status. Em suggest, escolha o modelo, confira a prévia sintética e só confirme se autorizar o consumo. Revise as conexões no ChatGPT. Não há modelos vinculados a rotinas no Portal.",
        "Review activity with status. In suggest, choose a model, check the sample preview and only confirm if you authorize usage. Review connections in ChatGPT. No models are linked to Portal routines.",
      ),
      actions: ["status", "suggest"],
    },
  ];
  return (
    <section className="stack">
      <h2>
        <Plug />
        {t("Integrações", "Integrations")}
      </h2>
      <p>
        {t(
          "Nenhuma conta vinculada ao Portal. Para testar, use um terminal na raiz do projeto com o SDK .NET 11. As credenciais ficam fora do Portal.",
          "No accounts linked to the Portal. To test, use a terminal at the project root with the .NET 11 SDK. Credentials stay outside the Portal.",
        )}
      </p>
      {options.map(
        ({ name, slug, doc, preparation, scope, login, follow, actions }) => (
          <details key={name}>
            <summary>
              {name} · {t("Desconectado", "Disconnected")}
            </summary>
            <div className="stack">
              <p className="notice">{scope}</p>
              <ol className="steps">
                <li>{preparation}</li>
                <li>
                  <code>
                    dotnet run --project dotnet/DayByDay.Integrations -- {slug}{" "}
                    check
                  </code>
                </li>
                <li>{login}</li>
              </ol>
              <strong>{t("Operações opcionais", "Optional operations")}</strong>
              <p>{follow}</p>
              {actions.map((action) => (
                <code key={action}>
                  dotnet run --project dotnet/DayByDay.Integrations -- {slug}{" "}
                  {action}
                </code>
              ))}
              <ContextHint>
                {t("Guia completo", "Full guide")} · docs/integrations/{doc}.md
              </ContextHint>
            </div>
          </details>
        ),
      )}
    </section>
  );
}
