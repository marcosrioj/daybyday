# Segurança e privacidade

Leia o [modelo de ameaças](daybyday-threat-model.md) e o [guia de recuperação](../operations/recovery.md). A implementação privilegia proteção em repouso. O dono precisa de uma frase forte que não seja a do sistema. Prefira uma frase longa e aleatória criada por gerenciador. O limite funcional é de 16 a 256 caracteres, pelo menos seis distintos e sem controles. A prova de configuração e o material de recuperação são aleatórios, separados da senha.

```mermaid
stateDiagram-v2
  [*] --> Bloqueado
  Bloqueado --> Aberto : prova inicial + frase + teste do kit
  Bloqueado --> Aberto : frase + fator registrado
  Aberto --> Aberto : atividade humana antes do prazo absoluto
  Aberto --> Bloqueado : manual, expiração, troca ou reinício
  Bloqueado --> Bloqueado : vencimentos e backup sem conteúdo
```

## Chaves e sessão

- A [derivação](../../dotnet/DayByDay.Security/Crypto.cs) usa Argon2id v1 do aplicativo, salt aleatório de 16 bytes, 64 MiB, três iterações e paralelismo dois. Há uma derivação simultânea e espera exponencial de até 60 segundos após falha. Não há hash independente da frase. A prova é a abertura autenticada da chave aleatória de 256 bits. O limite de tentativas é volátil. Meça latência e memória na máquina final antes de calibrar outra versão. Consulte [OWASP Password Storage](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html).
- O envelope MAC usa segredo da máquina. A chave da frase e a do kit embrulham a mesma chave de dados separadamente. AES-256-GCM usa nonce aleatório de 96 bits, tag de 128 e contexto versionado por finalidade, UUID e revisão conforme o campo. Os textos de um item formam um único documento cifrado. Trocar a frase gera novo salt e envelope em operação condicional. Rotacionar a chave dos dados é uma operação offline separada. Reutilizar a mesma chave do kit não protege contra a perda anterior do kit. [OWASP Cryptographic Storage](https://cheatsheetseries.owasp.org/cheatsheets/Cryptographic_Storage_Cheat_Sheet.html).
- O arquivo `key` do kit é usado uma vez na tela de criação para testar o envelope. Nunca envie `identity` ao Portal. Na restauração, a CLI recebe o kit pelo caminho local, autentica a cópia, testa a chave e exige frase nova para promover. Mantenha os arquivos do kit em uma pasta privada à sua escolha. Se o kit e a instalação ficarem no mesmo disco, uma falha pode inutilizar ambos. Considere guardar outra cópia protegida do kit em local independente. Uma frase sozinha não decifra um arquivo age.
- Cada desbloqueio substitui a sessão anterior e cancela o token de execução anterior. Cookies __Host-Day e __Host-Anti são Secure, HttpOnly, Strict e Path=/. A dupla apresentação de CSRF é adicional à origem exata. Inatividade inicial de 5 minutos, ajustável de 1 a 60, máximo absoluto de 8 horas. Apenas o endpoint de atividade altera o prazo de inatividade. A API confere expiração a cada entrada e o watchdog verifica mesmo sem navegador. [OWASP Session Management](https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html).
- O bloqueio zera o buffer da chave ativa e pede cancelamento das requisições e conexões. Strings gerenciadas, memória do navegador e efeitos já confirmados não são apagáveis dessa forma. Não há execução autônoma concedida para dados privados. A configuração local externa precisa de integridade e permissões privadas. O segredo da máquina autentica a configuração. Um invasor pode apagar, reordenar ou restaurar versões inteiras antigas. Não há contador monotônico confiável fora do banco.

## O que pode ser inferido

| Superfície | Visível sem desbloquear | Protegido ou excluído | Risco |
|---|---|---|---|
| security.owner | Existência, revisão, salt, prazo e tamanhos dos envelopes | Chave dos dados, sentinela, metadados do fator via chave da máquina | Tentativas offline contra a frase e reversão de versão |
| security.muse / audit | Ocorrência, escopo, correlação e resultado | Hash e expiração do grant protegidos. Token não é persistido e tabela muse não é exportada | Frequência e horário de acesso |
| planning.items, history, outbox | UUID, versão, criação, relações e tamanho | Título, nota, tags, lista, tipo, prioridade, status, datas de negócio e recorrência no documento cifrado. Outbox sem conteúdo | Quantidade de registros e ritmo de edição |
| automation.routines | UUID, versão, tamanho | Agenda e progresso sob chave de máquina, nome e snapshot sob chave de dados | Com acesso à configuração local é possível conhecer horários e tipo |
| automation.runs | IDs, horário previsto e de encerramento, estado | Ticket protegido pela máquina, resultado e revisões para aprovação pela chave dos dados | Padrões de rotina. Status operacional não comprova sozinho que houve efeito |
| operations | UUID, horários, tamanho, estado e erro sanitizado | Caminho externo configurado localmente, chaves fora do banco | Frequência e volume de trabalho |
| Pasta | ID, horário, versões, destinatário por hash, tamanho e assinatura | Conteúdo inteiro via age. Integridade verificada antes da abertura | Disponibilidade e cópia de arquivos antigos |
| Navegador e diagnóstico | Preferência de idioma e fuso, códigos, IDs, resultados de manutenção e contagens | Sem registros em Web Storage, notificações do SO ou conteúdo no SignalR. Enquanto aberto, o navegador vê o texto | Extensão hostil ou sessão local exposta |
| Provedores | Cadastro ChatGPT e recibo local cifrados em diretório à parte | Tokens transitórios. O host não restaura acesso a provedores | Há dados visíveis ao provedor somente após autenticação e ação da CLI |

A arquivação é reversível. Ainda não há expurgo individual de itens, revisões, recibos de execução ou auditoria. A outbox é consumida após transmissão. Uma remoção da instalação precisa considerar volume, configuração, kit, pares locais e cópias remotas de forma independente. Backups antigos sobrevivem à remoção do banco.
