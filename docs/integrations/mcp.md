# MCP local

O servidor é o DayByDay. O Portal e o cliente MCP têm credenciais independentes. O perfil Muse começa sem segredo e é a única concessão disponível. O servidor usa o [SDK C#](https://github.com/modelcontextprotocol/csharp-sdk) 2.4.1, [Streamable HTTP](https://modelcontextprotocol.io/specification/latest/basic/transports) sem sessão em POST /api/mcp. O handshake de compatibilidade testado usa 2025-11-25. Os demais perfis de versão e o [fluxo OAuth MCP](https://modelcontextprotocol.io/specification/latest/basic/authorization) não foram validados.

1. Verifique o HTTPS local e mantenha o cofre aberto. Em Configurações → Muse, leia o escopo, informe a frase novamente e gere a credencial. Guarde o segredo de 256 bits exibido uma vez apenas no armazenamento seguro de um cliente compatível. Não use argumentos, URL ou arquivo de projeto.
2. Informe a URL exata `https://localhost:7443/api/mcp` ao cliente local. Escolha Streamable HTTP com Authorization Bearer. Use o cofre de credenciais do cliente para o valor. O cliente precisa confiar na CA local sem exceção TLS. Se enviar Origin, deve ser a origem exata do Portal. Não encaminhe cookies. Não use cliente que exija cabeçalhos em texto aberto.
3. Faça initialize, tools/list e uma chamada today_get com argumentos vazios. Confira resources/list e resources/read. O resumo retorna somente data, contagens e indicador de limite. Considera Vancouver e os 200 itens mais recentes. Não há tool de desbloqueio.
4. Bloqueie o cofre e confirme a recusa. Desbloqueie e revogue ou gere um novo segredo no mesmo painel. O anterior perde acesso na chamada seguinte. A validade é 24 horas. Em 401 confira a sessão do dono, a expiração e a rotação. Em 403 confira a origem. O teste sintético é [http_checks.py](../../tests/http_checks.py).

Para clientes que administram o perfil pela API do Portal, `POST /api/muse` devolve uma string JSON. Leia o valor de `response.json()` diretamente. A emissão devolve a credencial e a revogação devolve `""`. A versão anterior devolvia um objeto com o campo `token`. O protocolo de acesso do cliente MCP continua usando Bearer.

| Operação | Serviço e rota | Escopo | Efeito e aprovação | Teste |
|---|---|---|---|---|
| today_get e daybyday://planning/today | TaskItemService.Today e GET /api/planning/today | today.read | Leitura idempotente, sem envio externo. Reautenticação na concessão | Lista, chamada, leitura do recurso, rejeição de confirmed e revogação |

```mermaid
sequenceDiagram
  participant C as Cliente
  participant B as LocalAccessMiddleware
  participant A as Segurança
  participant P as Planning
  C->>B: POST MCP
  B->>A: Host, Origin, Bearer e cofre
  A-->>B: autorização e auditoria inicial
  B->>P: SDK e escopo revalidado
  P-->>B: contagens
  B->>A: resultado HTTP sem conteúdo
  B-->>C: JSON-RPC
```

O corpo é limitado a 64 KiB, profundidade 12, sem query, lotes ou propriedades duplicadas. A janela MCP é de 60 requisições por minuto na instalação. O SDK atende descoberta e negociação. O catálogo não oferece leitura por lista nem rascunhos, conclusão, disparo e consulta de rotinas. Não habilite um proxy REST para contornar esses limites. A auditoria atual registra início e resultado HTTP das chamadas autorizadas. Ainda não diferencia todas as negativas e erros de negócio dentro de JSON-RPC.
