# Padrões do Querify no DayByDay

O [mapa de referências](../architecture/reference-map.md) identifica os documentos e exemplos consultados no Querify. A [decisão de arquitetura](../architecture/README.md) explica por que a instalação tem um único proprietário, um processo web e um banco PostgreSQL.

## Onde alterar o código

O [host](../../dotnet/DayByDay.Host/Program.cs) configura o servidor e os adaptadores HTTP, SignalR e MCP. A [composição dos módulos](../../dotnet/DayByDay.Host/Extensions/ServiceCollectionExtensions.cs) registra cada projeto pelo seu método `Add*Business()` e carrega os controladores das bibliotecas no MVC.

| Módulo | Projetos de negócio | Responsabilidade |
|---|---|---|
| Planning | [TaskItem](../../dotnet/DayByDay.Planning.Portal.Business.TaskItem) | Criação, atualização, histórico, listagem e resumo do dia |
| Automation | [Routine](../../dotnet/DayByDay.Automation.Business.Routine) e [Run](../../dotnet/DayByDay.Automation.Business.Run) | Definições e prévia da agenda em Routine. Pedidos, processamento e decisões em Run |
| Security | [Session](../../dotnet/DayByDay.Security.Portal.Business.Session), [WebAuthn](../../dotnet/DayByDay.Security.Portal.Business.WebAuthn) e [MuseGrant](../../dotnet/DayByDay.Security.Portal.Business.MuseGrant) | Sessão, segundo fator e concessão MCP. Os três compartilham a [persistência de segurança](../../dotnet/DayByDay.Security.Common.Persistence) |
| Operations | [Backup](../../dotnet/DayByDay.Operations.Business.Backup) e [Watchdog](../../dotnet/DayByDay.Operations.Worker.Business.Watchdog) | Solicitação e relatório de cópia, bloqueio do cofre e publicação de mudanças |

A [manutenção](../../dotnet/DayByDay.Tools.Maintenance) executa migração, verificação, recuperação e rotação fora do atendimento HTTP. O host preserva os argumentos da linha de comando usados pelo Docker. A ferramenta de integrações externas permanece separada do processo web.

## Como acrescentar uma operação

1. Escolha o projeto da funcionalidade. Para uma nova funcionalidade, crie um projeto físico, inclua-o na [solução](../../DayByDay.slnx) e referencie-o diretamente no host e nos [testes](../../tests/DayByDay.Tests/DayByDay.Tests.csproj). Registre o serviço e os handlers em `Extensions/ServiceCollectionExtensions.cs`. Centralize versões em [Directory.Packages.props](../../Directory.Packages.props).
2. Declare cada contrato em seu próprio arquivo em `DayByDay.Models.<Módulo>/Dtos/<Funcionalidade>`. Separe os pedidos de criação e atualização do DTO de leitura. Os pedidos de escrita declaram os próprios campos, sem herança. Instantes usam UTC e o sufixo `Utc`. Datas sem horário usam `DateOnly`.
3. Mapeie a rota e o resultado HTTP em `Controllers`. Injete a interface de `Abstractions`. Em `Service`, abra a atividade com um nome fixo e envie uma única operação pelo MediatR, propagando o cancelamento. A [telemetria](../../dotnet/DayByDay.Common.Infrastructure.Telemetry/FeatureTelemetry.cs) usa a fonte `DayByDay.Business` sem conteúdo, identificadores pessoais ou credenciais.
4. Mantenha o pedido e o handler juntos em `Commands/<Ação>` ou `Queries/<Ação>`. Por exemplo, [CreateTaskItem](../../dotnet/DayByDay.Planning.Portal.Business.TaskItem/Commands/CreateTaskItem) contém `TaskItemsCreateTaskItemCommand` e seu handler. Extraia fases longas para métodos ou colaboradores da ação. As regras puras compartilhadas pertencem a `Common.Domain/BusinessRules/<Funcionalidade>`.
5. Para um erro que o cliente possa corrigir, use `ApiErrorException` com código estável. O [middleware](../../dotnet/DayByDay.Host/Middleware/ApiErrorHandlingMiddleware.cs) associa a correlação ao erro. Cadastre a tradução no [Portal](../../apps/portal/src/platform/api.ts). A [referência HTTP](README.md) detalha os status.
6. Adicione testes em `Tests/<Funcionalidade>` e cubra as alterações observáveis no [ensaio HTTP](../../tests/http_checks.py). Para mudanças de contrato, exporte o OpenAPI do servidor e regenere os tipos do Portal conforme o [guia de execução](../execution-guide.md).

## Escritas, leituras e persistência

Um comando retorna `Guid`, `bool`, `string` ou termina sem valor. O cliente consulta o estado atualizado em outra requisição. A criação de tarefas e rotinas retorna 201 com UUID, a atualização retorna 200 e o trabalho enfileirado retorna 202 com UUID de correlação. A prévia de uma rotina e os desafios WebAuthn usam POST por causa do corpo ou da cerimônia e têm respostas próprias de consulta.

As [consultas de tarefas](../../dotnet/DayByDay.Planning.Portal.Business.TaskItem/Queries/GetTaskItemList) usam `AsNoTracking`, ordenação estável, paginação e projeção antes de materializar. Como o conteúdo é cifrado, a projeção SQL lê o necessário para autenticar e decifrar cada linha. O Portal pesquisa o texto localmente. Ao mudar filtros e ordenação, confira os índices da [migração](../../dotnet/DayByDay.Tools.Maintenance/Migrations/001.sql).

As entidades EF contêm dados. As [regras de gravação](../../dotnet/DayByDay.Planning.Common.Persistence/DbContext/Rules/TaskItemSaveRules.cs) validam versão, histórico e instante antes de incluir a mudança na outbox. Uma execução que altera tarefas compartilha a conexão Npgsql e a transação com o contexto de Planning. [O teste de composição](../../tests/DayByDay.Tests/Tests/Host/PersistenceRegistrationTests.cs) verifica as duas ordens de registro e o isolamento entre escopos.

## Processamento local

- O [agendador](../../dotnet/DayByDay.Automation.Business.Run/HostedServices/RunScheduler.cs) cria um escopo. O [serviço de processamento](../../dotnet/DayByDay.Automation.Business.Run/Service/RunProcessorService.cs) despacha o [comando](../../dotnet/DayByDay.Automation.Business.Run/Commands/ProcessDueRuns) que coordena a transação, a execução e a falha. O Watchdog segue o mesmo fluxo.
- Ao configurar ou desbloquear o cofre, a sessão publica `VaultUnlockedNotification`. O [serviço de notificação](../../dotnet/DayByDay.Automation.Business.Routine/Service/RoutineNotificationService.cs) inicia a criação das três rotinas pausadas apenas se a tabela estiver vazia. Consultar rotinas não inicializa dados nem adquire a trava do agendador.
- A instalação individual dispensa identidade de tenant, cobrança, broker, cache distribuído e outro agendador. A outbox e o SignalR avisam o Portal. As operações de banco e os testes de recuperação usam PostgreSQL real.

Os [testes de arquitetura](../../tests/DayByDay.Tests/ArchitectureTests.cs) verificam dependências, convenções físicas, registros, respostas, consultas EF e uso de UTC. A revisão de SQL e os ensaios de concorrência complementam essas verificações.
