# Backend e contratos

A entrada é [Program.cs](../../dotnet/DayByDay.Host/Program.cs). Para o runtime use o [SDK 11.0.101](https://dotnet.microsoft.com/en-us/download/dotnet/11.0), runtime 11.0.1, [C# 15](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-versioning), EF Core 11.0.1, [Npgsql EF 11.0.0](https://www.nuget.org/packages/Npgsql.EntityFrameworkCore.PostgreSQL/11.0.0). O restore e o build verificam os TFMs e dependências de [Directory.Packages.props](../../Directory.Packages.props). O Portal usa React e DOM 19.3.1 via lockfile em npm, com [versões de referência](https://react.dev/versions).

## Criação de tarefa, passo a passo

1. Com o cofre aberto o Portal envia POST /api/planning/tasks. O JSON mínimo tem `id` UUID v4 do rascunho e `title`. Exemplo sintético `{"id":"260f8dbd-48ce-4f67-bb51-acd13aa1cc8e","title":"Ler o guia","dueDate":"2026-12-18"}`. Formatos, opcionalidade e demais operações estão no [OpenAPI](openapi.json). A rota /api/openapi/v1.json exige cofre aberto.
2. [Boundary](../../dotnet/DayByDay.Host/Boundary.cs) exige TLS, Host, Origin, token e cookie correspondentes. GET /api/session entrega csrf e o estado. Em mutações REST, envie o valor em X-CSRF e preserve os cookies. Atualize depois de autenticar. Não grave esses valores nos exemplos de cliente.
3. [TaskItemController](../../dotnet/DayByDay.Planning.Portal.Business.TaskItem/TaskItemController.cs) chama TaskItemService, que despacha o [comando](../../dotnet/DayByDay.Planning.Portal.Business.TaskItem/Commands/SaveItem/SaveItemCommandHandler.cs). TaskRules verifica datas, tipo, limites e recorrência. O comando cifra o DTO com contexto do UUID e revisão, persistindo a entidade e a outbox em SaveChangesAsync, uma transação EF.
4. O retorno HTTP 201 contém o UUID. Repetir o mesmo rascunho intacto recupera o ID. Se a versão mudou ou os dados divergem, faça uma leitura nova e revise o conflito 409. PUT /api/planning/tasks/{id} exige o ID da rota e a versão atual. O histórico cifra a versão anterior com contexto separado. HTTP 200 devolve o ID.
5. O Watchdog invalida consultas pelo hub autenticado /hub, sem enviar conteúdo. GET /api/planning/tasks?offset=0&limit=200 usa projeção mínima, ordem por criação e ID e leitura sem rastreamento. Cada página é autorizada e decifrada em memória. GET /api/planning/tasks/{id}/history limita a cem versões anteriores. O teste de ponta a ponta é [http_checks.py](../../tests/http_checks.py).

## Contratos especiais

- Erros de negócio usam errorCode e messageError como chaves estáveis, com data para correlação. O Portal traduz por categoria HTTP. Validação estrutural 400, sessão 401, origem ou CSRF 403, conflito 409, regra 422. Um erro inesperado devolve chave genérica e UUID. Kestrel, SignalR, MCP e o limitador podem emitir respostas próprias.
- POST /api/automation/routines/{id}/run recebe ID do pedido e simulate. POST /api/operations/backups enfileira uma cópia. Ambos respondem 202 com correlação. GET /api/automation/runs limita a cem execuções. Aprovar, rejeitar e cancelar são ações explícitas no recurso da execução.
- Configuração de sessão, prova WebAuthn e rotação do segredo Muse usam contratos próprios para o protocolo. A sessão só é entregue em cookie. O servidor retorna a credencial MCP uma vez. O [SDK MCP](../integrations/mcp.md) controla o JSON-RPC.
- Apenas Planning usa DbContext. As transações de Automation usam Npgsql e integram a mesma conexão e transação ao PlanningDb. Security e Operations usam comandos parametrizados. Há limites físicos de projeto e schema, mas todos rodam no mesmo processo. Os controladores de sessão e as operações protocolares não usam MediatR.

## Persistência

A [migração inicial SQL](../../dotnet/DayByDay.Host/Migrations/001.sql) é recurso do host, executado como migrator por `./daybyday up` em transação com trava. Cada schema tem tabela migrations. A DDL é a fonte de verdade. A ferramenta recusa versões desconhecidas. Para evoluir, adicione uma migração incremental, ajuste o validador e o conjunto de versões aceitas pelo serviço de cópias, teste ida e recuperação da revisão anterior. Não use EnsureCreated nem altere o volume no lugar. O [guia de operação](../operations/README.md) cobre mudança de major e rollback.
