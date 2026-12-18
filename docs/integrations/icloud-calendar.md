# Leitura de Calendário do iCloud

O adaptador CalDAV roda somente na ferramenta .NET no host. O Portal continua desconectado. Os testes automatizados utilizam XML e iCalendar sintéticos.

## Conectar para um teste

1. Com o SDK de [global.json](../../global.json) instalado, abra a raiz do projeto em terminal interativo no Linux ou no macOS. Confirme que o Calendário do iCloud já está ativo na sua conta.
2. Entre diretamente em [account.apple.com](https://account.apple.com/). Para uma conta com autenticação de dois fatores, em **Início de Sessão e Segurança → Senhas específicas de apps**, escolha gerar uma senha. Identifique-a como DayByDay. Consulte as [instruções da Apple](https://support.apple.com/en-ca/102654). Esta credencial pode permitir outras operações no iCloud. O cliente limita o uso a consultas CalDAV.
3. Execute `dotnet run --project dotnet/DayByDay.Integrations -- icloud check`. Informe o e-mail e a senha **específica** com hífens nos campos ocultos do terminal. Nunca use a senha principal. O processo só envia Basic sobre TLS para `caldav.icloud.com` e hosts de partição `pNN-caldav.icloud.com`. Não há client ID, callback, OAuth ou permissão de escrita na CLI.
4. Aguarde a contagem das agendas. Se quiser ler uma delas, execute `dotnet run --project dotnet/DayByDay.Integrations -- icloud read` e escolha pelo número. A CLI imprime apenas a contagem de registros. A saída do processo descarta as credenciais. Nenhuma conta fica conectada.
5. Para desconectar na Apple, remova a senha DayByDay em **Senhas específicas de apps**. Trocar a senha principal também revoga essas credenciais. Gere outra somente se quiser voltar a testar.

## O que conferir

O cliente solicita principal, coleção de calendários e calendários com `PROPFIND`. Um `REPORT` traz os recursos com ETag e conteúdo conforme [CalDAV](https://www.rfc-editor.org/info/rfc4791/). A leitura exige TLS, resposta 207 XML, até 4 MiB e hosts permitidos. DTD, entidades externas, redirecionamento HTTP automático e URLs embutidas nos eventos ficam bloqueados. As chaves distinguem calendário, UID e RECURRENCE-ID. A série permanece em formato original. Não há expansão geral de recorrência, cache persistente, gravação com If-Match ou revisão de convites. Nenhum token universal de sincronização é presumido.

Para `authorization_required`, confira o e-mail e a validade da senha específica. Para `untrusted_destination` ou `invalid_caldav`, pare e valide o host/contrato com o provedor. Não desative TLS. A conectividade com partições reais e o comportamento de redirecionamento da sua conta ainda precisam de teste humano. Rode `dotnet test tests/DayByDay.Integrations.Tests -c Release` para conferir rejeição de origem maliciosa, XXE e distinção de exceções.
