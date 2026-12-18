# Leitura do Google Calendar

A ferramenta .NET transitória funciona no host Linux ou macOS. O Portal continua desconectado. Nenhuma conta foi usada nos testes de contrato.

## Cadastrar uma aplicação de computador

1. Instale o SDK indicado em [global.json](../../global.json) e abra um terminal na raiz. O navegador padrão deve estar na mesma máquina. No Linux, confira a presença de `/usr/bin/xdg-open`. No Mac, use `/usr/bin/open`.
2. No [Google Cloud Console](https://console.cloud.google.com/), selecione um projeto pessoal dedicado. Em **APIs e serviços → Biblioteca**, habilite **Google Calendar API**. Em **Google Auth Platform → Branding**, informe o nome DayByDay e um endereço de suporte.
3. Em **Audience**, use **External** para uma conta pessoal, mantenha **Testing** e adicione apenas sua conta a **Test users**. Em **Data Access**, selecione os dois [escopos somente leitura](https://developers.google.com/workspace/calendar/api/auth) abaixo. O acesso do Google cobre a conta. A ferramenta restringe a leitura dos eventos à agenda escolhida.
4. Em **Clients → Create client**, escolha **Desktop app**. Anote o ID e guarde o segredo do registro, se emitido, em um gerenciador de senhas. O [fluxo OAuth para desktop](https://developers.google.com/identity/protocols/oauth2/native-app) usa `http://127.0.0.1:1461/` em ambos os sistemas. O tipo desktop não pede uma origem JavaScript. Nenhuma porta deve ser publicada no Docker.
5. No terminal, execute `dotnet run --project dotnet/DayByDay.Integrations -- google check`. Informe o ID, depois o segredo do cliente apenas no prompt oculto se o cadastro exigir. No navegador, confirme a conta e as permissões. A senha Google fica no site do Google. O servidor efêmero valida state e troca o código com PKCE. Espere uma contagem de calendários.
6. Para ler eventos, execute `dotnet run --project dotnet/DayByDay.Integrations -- google read`. Autorize novamente e selecione pelo número. O resultado é uma contagem de registros. Nomes vindos do provedor são apresentados como texto escapado no terminal. Nenhuma nota, descrição ou participante é exibido. Fechar o processo descarta a sessão e o conteúdo.

| Escopo | Uso |
|---|---|
| `https://www.googleapis.com/auth/calendar.calendarlist.readonly` | Listar agendas disponíveis |
| `https://www.googleapis.com/auth/calendar.events.readonly` | Ler eventos da agenda selecionada |

## Limites, falhas e revogação

O adaptador reúne as páginas antes de devolver uma nova fotografia da origem. Conserva a série e o início original da exceção. Na [sincronização incremental](https://developers.google.com/workspace/calendar/api/guides/sync), o último cursor só muda após a última página. Com HTTP 410, descarta a camada remota daquela agenda e reinicia uma vez. Edições locais ficam fora dessa camada. O teste `GoogleReplacesOnlyRemoteSnapshotAfterGoneAndPaginates` cobre o contrato. A CLI usa a leitura inicial. Ainda faltam persistência cifrada do cursor, polling contínuo, comparação visual e escrita com aprovação.

- `callback_unavailable` indica que o listener não abriu. Confira a porta 1461 e feche apenas processos reconhecidos. Em `consent_denied` ou `scope_missing`, confira o usuário de teste e os dois escopos. Se a resposta indicar cliente inválido, revise o tipo desktop e o segredo no próximo teste.
- Para revogar, encontre DayByDay em [Conexões da Conta Google](https://myaccount.google.com/connections), abra os detalhes e remova o acesso. Exclua o cliente no Console se quiser encerrar o cadastro.
- Testes sem rede de provedor usam `dotnet test tests/DayByDay.Integrations.Tests -c Release`. Faltam login real, consentimento e leitura em uma conta de teste autorizada.
