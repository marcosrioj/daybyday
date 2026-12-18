# Entrega incremental

Base em 17/12/2026, main limpa em 429ce62. Um proprietário local, instalação nova, sem dados pessoais ou contas de teste reais.

1. Confirmar referências e riscos. Fixar ferramentas e criar solução, instalação, migrações e CI.
2. Exercitar criação, bloqueio, captura, reinício, leitura e recuperação isolada com uma sentinela sintética.
3. Ligar tarefas, agenda, histórico, rotinas, aprovação, cancelamento e aviso de mudança.
4. Isolar provedores atrás de consentimento. Validar protocolos por contratos e MCP por HTTP.
5. Reinstalar por lock, revisar acessibilidade, ameaças e documentação, registrar resultados por ambiente.

A disponibilidade de um contrato ou uma interface não comprova ativação. [Evidências](verification.md).

## Estado ao fim do ensaio

| Etapa | Estado local | Continuação |
|---|---|---|
| 1 | [Referências](architecture/reference-map.md), [ameaças](security/daybyday-threat-model.md), solução, CI e Compose entregues | Executar CI se o proprietário publicar o código |
| 2 | PostgreSQL 19 nativo e TLS no Linux. Backup verificado, rotação com rollback e sessão recuperada em banco novo. Restauração no Docker Desktop para Linux após mover a pasta do kit | Repetir no Mac e testar a rotação nos contêineres |
| 3 | Portal cotidiano, agenda e notas, três modelos, execução persistente, proposta e aprovação verificadas | Ampliar regras e cronograma nos pontos do [backlog](future/README.md) |
| 4 | Parcial. Adaptadores na CLI com contratos sintéticos e MCP de leitura local. Nenhum provedor externo ativado | Priorizar o vínculo do Portal, consentimentos e testes em contas de ensaio autorizadas |
| 5 | Build, testes locais, validação visual e [matriz](verification.md) | Validar o percurso do Compose em estação de testes antes de inserir conteúdo pessoal |

## Compatibilidade do backend

A reorganização seguiu os [padrões do Querify](backend/patterns.md) e manteve as 28 operações HTTP, os códigos de sucesso e o SQL da migração inicial. O Portal foi atualizado junto com a API. Clientes gerados pelo OpenAPI devem atualizar os nomes dos modelos e ler o resultado de `POST /api/muse` como [string JSON](integrations/mcp.md). Para voltar à versão anterior, use o Portal e o host da mesma revisão. A reorganização não exige conversão da base.

## Comandos e retomada

Os diretórios abaixo foram temporários e não fazem parte da instalação. Comandos da raiz, em shell de desenvolvimento Linux. Verifique o SDK e adapte o PATH em outra máquina.

```sh
export PATH="/tmp/dd-sdk:/tmp/dd-pg19/bin:/tmp/dayops/age:$PATH"
export DOTNET_ROOT=/tmp/dd-sdk DOTNET_CLI_HOME=/tmp/dd-home NUGET_PACKAGES=/tmp/dd-nuget
dotnet restore --locked-mode -m:1
dotnet build -c Release --no-restore -m:1 -p:UseSharedCompilation=false --disable-build-servers
dotnet test -c Release --no-build -m:1
dotnet format DayByDay.slnx --verify-no-changes --no-restore
python3 -B devops/local/docker/test_ops.py
python3 tests/docs.py
(cd apps/portal && npm ci --strict-peer-deps && npm run lint && npm run typecheck && npm run locales:check && npm test && npm run build)
```

O ensaio com interface usou as dependências temporárias do NSS e Playwright. O fluxo padrão em máquina limpa consta no [guia](execution-guide.md).

```sh
export PATH="/tmp/day-portal-libs/usr/bin:$PATH"
export LD_LIBRARY_PATH="/tmp/day-portal-libs/usr/lib/x86_64-linux-gnu:${LD_LIBRARY_PATH:-}"
export PLAYWRIGHT_BROWSERS_PATH=/tmp/day-portal-browsers
(cd apps/portal && npm run e2e)
ASPNETCORE_WEBROOT="$PWD/apps/portal/dist" DAY_BROWSER_TEST="$PWD/apps/portal/live.sh" tests/native.sh
```

Para repetir o ensaio de recuperação com o kit local, execute `python3 -B devops/local/docker/test-compose.py` com Docker e a porta 7443 livre. O teste gera uma instalação descartável. Não repetir uma ação de provedor para confirmar o resultado de outra. Não há pedidos de envio ou migração pessoal em andamento. Nenhum push realizado nesta entrega.
