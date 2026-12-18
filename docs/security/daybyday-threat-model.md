# Modelo de ameaças do DayByDay

## Resumo e escopo
Premissas explícitas do proprietário no pedido de implementação. Um usuário em Linux ou macOS, estação privada, Docker local, serviço sem ingresso externo. Ativos críticos são conteúdo, kit de recuperação, controle de sessão, integridade da agenda e capacidade de recuperar. Um navegador, um cliente MCP, um backup e o banco são fronteiras distintas. CI só usa material sintético. A avaliação abaixo orienta a implementação. Conferir a cobertura em [verificação](../verification.md).

## Componentes e fronteiras
```mermaid
flowchart LR
  Browser -->|HTTPS cookie e CSRF| Host
  Muse -->|HTTPS Bearer| Host
  Host -->|SCRAM dayapp| DB
  DB -->|dump por daybackup| Backup
  Backup -->|age e assinatura| Pasta
  Pasta -->|somente leitura| Ensaio
  Kit -->|caminho local| Ensaio
  Ensaio --> Isolado
```
## Agressores e caminhos prioritários
|Entrada e abuso|Probabilidade / impacto|Prioridade e defesa a verificar|
|---|---|---|
|Página hostil tenta criar dono, capturar sessão ou alterar uma tarefa|alta, navegador compartilhado / alto|Crítica. Vincular loopback, exigir Host, Origin, antiforgery, segredo local e unicidade no banco em DayByDay.Host.|
|Outra pessoa vê aba ou reutiliza cookie|média / alto|Alta. Bloqueio no servidor, prazos, cancelar requisições, CSP e limpeza no Portal. A tela aberta expõe o conteúdo.|
|Disco ou cópia roubados, tentativa de adivinhar frase|média / alto|Alta. Argon2id, envelope AEAD e age. Quem obtiver o kit e o par cifrado pode restaurar os dados sem a frase original. Restrinja o acesso ao kit e proteja o disco.|
|Banco substitui campos, autorização ou cron, pasta entrega dump hostil|média / alto|Alta. Autenticar contexto e revisão, manifesto assinado, ensaio isolado sem efeitos. Rollback integral requer âncora independente atualizada.|
|Extensão, prompt ou cliente com chave roubada tenta ampliar escopo|média / alto|Alta. Somente catálogo mínimo, tempo limitado e auditoria. Nunca interpretar instruções como ferramentas.|
|Queda após efeito, esgotamento de espaço ou negação local|alta / médio|Alta. Unicidade, transações, limites, conservar cópia anterior e reconciliar efeito externo incerto.|
|Dependência ou runner adulterado|baixa / alto|Alta. Revisar locks, hashes, privilégios e imagens antes da publicação.|

## Limites e revisão
Controle do daemon, root, malware da sessão e extensão com acesso à página permitem observar chaves em uso, trocar o programa e capturar teclado. Adote conta de sistema exclusiva, bloqueio de tela, atualizações, FileVault ou LUKS e Docker rootless onde compatível. Não há defesa contra destruição simultânea de todas as cópias ou perda de todas as chaves. Revisar especialmente middleware, criptografia, desserialização, SQL de migração, bootstrap e scripts de recuperação em cada alteração.
