# Trabalho pendente

## Antes de uso com dados pessoais

1. Repetir o ensaio do Docker Desktop para Linux no Docker Engine nativo e no macOS. Confirmar permissões privadas, UID/GID, loopback de fora da máquina, bloqueio de saída e volume após recriação. O perfil atual recusa o remapeamento rootless. Falta validar hardware arm64. Não há firewall geral de saída do app.
2. Testar a recuperação entre Linux e Mac após mover a pasta do kit, sem a instalação original. Medir com volume representativo e simular exaustão real de disco e desligamento abrupto. Retenção é somente simulação. A promoção é exclusiva de destino novo e não há substituição no lugar.
3. Calibrar Argon2id no equipamento, revisar as chaves da máquina e a proteção contra rollback. Falta expurgo seletivo e política de retenção de histórico e auditoria. Nenhuma rotina com segredos deve executar bloqueada.
4. Exercitar a acessibilidade com leitor de tela e zoom real, suspensão do sistema, teclas do hardware e expiração de abas em navegadores reais. O autenticador virtual não é prova do equipamento do proprietário.

## Produto e integrações

- Ações do agendador são três modelos, sem editor de etapas arbitrárias, concessões autônomas, renovação distribuída ou reprocessamento automático de efeitos externos. Falta uma linha de tempo por etapa com esforço e tentativas. O histórico mostra um resumo por execução. Ampliar a projeção de séries com exceções e revisar os limites das páginas.
- As conexões externas ficam na ferramenta transitória. Faltam vínculo contínuo no Portal, sincronização persistente, consentimento de escrita em calendários, conflitos de convite e edição, cache incremental completo e revisão de eventos em segundo plano.
- OneDrive precisa de validação com usuário real, pasta confirmada de forma durável, fila persistente, envio a partir do Portal e capacidade para cópias acima de 128 MiB. Não há operação automática na nuvem.
- ChatGPT ainda exige testes em conta elegível, renovação de sessão, catálogo por tarefa, orçamento, retenção e escolha na interface. O comando de sugestão só trabalha com exemplo sintético. Sem chamadas de IA a partir de eventos, notas, MCP ou tarefas.
- MCP fica no resumo reduzido. Ampliar por escopo exige concessões verificáveis por objeto, auditoria por ação e aprovação de propostas vinculadas às revisões. OAuth MCP e acesso remoto pelo Muse estão indisponíveis. Não criar túnel para teste.
- Os testes de arquitetura verificam dependências, contratos, registro de handlers, consultas EF, uso de UTC e posição da telemetria. Complementar a revisão de SQL e de efeitos indiretos em consultas e documentar a primeira migração incremental quando houver outra versão.
