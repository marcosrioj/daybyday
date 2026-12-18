# ADR 001 · processamento local

A unidade de operação é uma estação com um proprietário. O custo de serviços distribuídos e o risco de transmitir informações privadas orientam as decisões abaixo.

```mermaid
flowchart TD
  Portal -->|HTTPS| Host
  MCP --> Host
  Host --> Security
  Host --> Automation
  Security -->|VaultUnlockedNotification| Automation
  Automation -->|ITaskItemService| Planning
  Host --> Planning
  Host --> Operations
  Planning --> PostgreSQL
  Security --> PostgreSQL
  Automation --> PostgreSQL
  Operations --> PostgreSQL
  Maintenance -->|migração e recuperação| PostgreSQL
  PostgreSQL -->|dump| Backup
  Backup -->|age| Arquivos
  CLI -->|autorização transitória| Provedores
```

| Responsabilidade no Querify | Decisão local |
|---|---|
| APIs e frontend separados | Host único, mesma origem. Node serve só para compilar e testar. |
| Identidade e sessão | Cofre local, uma geração de sessão por vez. Login externo não abre o cofre. |
| Broker, cache distribuído, workers | Outbox de IDs no PostgreSQL, SignalR e BackgroundService. O recarregamento de consultas tolera repetição de avisos. |
| Hangfire e dashboard | Cronos e transações curtas no PostgreSQL. O utilitário de backup tem agenda independente. |
| Banco por serviço | Um banco, schemas distintos e quatro históricos SQL. As permissões isolam funções de infraestrutura. O mesmo dayapp acessa os módulos no processo. |
| Armazenamento e logs externos | Pares cifrados no bind, diagnóstico local mínimo, nenhum envio automático. |
| Identidade de tenant, cobrança e administração pública | Dispensadas por ser uma instalação de uso individual. |
| Servidor MCP independente | SDK no host, autorização sem cookie, sem endereço público. |

## Organização do backend

O [guia de padrões](../backend/patterns.md) mostra a fronteira entre host, funcionalidades, contratos e persistência. O [mapa de referências](reference-map.md) associa as decisões aos documentos e testes que as motivaram.

## Agendamento

Querify.Common.Infrastructure.Hangfire referencia Hangfire.Core 1.8.23 e Hangfire.PostgreSql 1.21.1. Conferimos metadados locais de licença (opção LGPL v3 no Core, LGPL v3 no storage) e dependência declarada de Npgsql 6.0.11 no storage. Não validamos esse par em execução no .NET 11. A [serialização de argumentos](https://docs.hangfire.io/en/latest/background-methods/passing-arguments.html), o armazenamento próprio de jobs e o risco de duas agendas exigiriam outra política de proteção. Optamos por uma única tabela de ocorrências e transações PostgreSQL curtas para os efeitos exclusivamente locais. O [Cronos](https://github.com/HangfireIO/Cronos) só calcula instantes. Os testes próprios exercitam transições de fuso.

A transação usa pg_advisory_xact_lock global, FOR UPDATE e unicidade por rotina/instante. O limite é uma execução local de cada vez. O mesmo commit aplica efeitos em Planning e conclui a execução. Queda antes do commit desfaz tudo e libera a trava. Falha de uma execução reverte o savepoint e conserva o registro. Falha da conexão desfaz a transação inteira. Não há lease distribuído ou garantias desse mecanismo para chamadas externas. Nenhum provedor participa da transação. Para adicionar trabalho externo serão necessários reserva renovável, geração, limite, recibo e reconciliação.

```mermaid
stateDiagram-v2
    [*] --> queued
    queued --> waiting_for_unlock : bloqueou
    waiting_for_unlock --> queued : desbloqueou
    queued --> cancelled
    queued --> failed
    queued --> completed : efeito local
    queued --> waiting_for_approval : proposta cifrada
    waiting_for_approval --> rejected
    waiting_for_approval --> completed : revisões válidas
```
