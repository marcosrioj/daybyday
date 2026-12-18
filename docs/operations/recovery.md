# Cópias locais e recuperação

O objetivo do ensaio é abrir registros cifrados em uma instalação separada, sem depender do banco original. **A restauração requer o arquivo cifrado, seu manifesto e o kit de recuperação correspondente.** Faça o primeiro ensaio antes de confiar dados pessoais à instalação e repita-o após atualizações.

## Criar e conferir

1. Após cadastrar o proprietário, use a ação de backup no Portal ou `./daybyday backup`. Guarde o UUID retornado. O ID confirma a fila, não a existência de um arquivo.
2. Execute `./daybyday status` e aguarde `completed`. O worker procura pedidos a cada dez segundos e consulta o último sucesso. Cópias automáticas são de seis em seis horas, ajustáveis no setup entre 1 e 168 horas. Após inatividade, uma cópia recupera o intervalo perdido. Em falha, a próxima tentativa automática aguarda cerca de dez minutos. O controle fica no PostgreSQL. Uma trava exclusiva no diretório serializa os ciclos. Após interrupção com estado `running`, somente um par publicado e válido pode ser marcado como sucesso.
3. Confira a presença de `UUID.age` e `UUID.json` na pasta configurada. Use o ID real nos exemplos. O UUID é público e pode aparecer no histórico. Segredos nunca devem ser digitados como argumentos.

```sh
ID='00000000-0000-4000-8000-000000000001'
./daybyday verify "$ID"
./daybyday retention --days 7 --weeks 4 --months 6
```

`verify` valida o par sem decifrá-lo. Espere `OK` e o tamanho em bytes. `retention` apenas simula, mostrando candidatos após preservar a união dos últimos 7 dias, 4 semanas, 6 meses e cópias ensaiadas registradas localmente. Um manifesto inválido interrompe a simulação. **Nenhum processo automático exclui arquivos**. Programe espaço para crescimento. Em `backup_failed`, confira `doctor`, espaço, acesso à pasta e integridade da chave pública. Não edite o manifesto, não troque destinatário durante uma execução e preserve os últimos pares válidos.

### Formato e limites

O utilitário e o servidor usam a mesma base PostgreSQL 19.0. O [pg_dump](https://www.postgresql.org/docs/19/app-pgdump.html) transmite um arquivo lógico customizado, consistente, com dados dos quatro schemas. O conjunto dispensa DDL vindo do backup. As migrações, chaves e permissões são recriadas pelo código versionado. O utilitário exige versões conhecidas das migrações e major igual para servidor, pg_dump e pg_restore.

| Componente | Incluído ou necessário |
| --- | --- |
| Dados da cópia | Envelope protegido do proprietário, tarefas, histórico, agenda, registros de auditoria, rotinas e suas execuções. |
| Excluídos | Sessões em memória, credencial do Muse, outbox, pedidos de backup e bloqueio, tabelas de migração, papéis e senhas do cluster. |
| Diretório privado da máquina | Credenciais de infraestrutura, TLS, segredo da máquina, assinatura privada, chaves públicas e configuração. Não transferir como método de recuperação. |
| Kit de recuperação | `key` abre o envelope de recuperação. `identity` decifra o arquivo age. `verify.pem` autentica o manifesto e `verify.sha256` identifica a chave. Confira a impressão guardada separadamente. |

A saída do dump passa diretamente ao [age 1.4.0](https://github.com/FiloSottile/age/releases/tag/v1.4.0). O utilitário conhece apenas o destinatário público, cujo hash é fixado fora do banco e da pasta compartilhada. Verifica os dois processos, grava somente bytes cifrados nessa pasta e sincroniza arquivos e diretório antes de confirmar. O payload do manifesto contém formato, UUID, data UTC, major, migrações, ID da chave, tamanho e SHA-256. Uma assinatura ECDSA P-256 com SHA-256 autentica os bytes originais desse payload. O JSON contém payload e assinatura codificados em Base64. O manifesto é publicado por último. Partes interrompidas, cópias sem manifesto e links simbólicos não são pares válidos.

## Ensaio isolado

Ajuste `KIT` para o caminho atual da pasta do kit. Ela pode ficar no mesmo disco da instalação, separada da pasta de cópias e da configuração. Se não houver a máquina antiga, recupere a mesma revisão do projeto, instale os [pré-requisitos](README.md) e reúna o kit e o par cifrado. Para um par copiado do OneDrive, use o [guia de recuperação pelo Graph](../integrations/onedrive.md) ou baixe ambos os arquivos por um canal autorizado, sem renomeá-los. A restauração local dispensa a conta externa. Não há autorização Graph automática por esse comando.

```sh
KIT="$HOME/DayByDay/kit"
openssl dgst -sha256 "$KIT/verify.pem"
```

Compare a impressão digital exibida pelo OpenSSL com a registrada em separado. Se coincidirem, ensaie a restauração a partir da pasta de cópias configurada.

```sh
./daybyday restore --dry-run "$ID" --kit "$KIT"
```

Para ensaiar sem configuração anterior ou usar outra pasta de cópias, indique a origem com `--from`.

```sh
ORIGEM="$HOME/DayByDay/backups"
./daybyday restore --dry-run "$ID" --kit "$KIT" --from "$ORIGEM"
```

O diretório de origem deve ser local, privado, de sua propriedade e sem links simbólicos. O utilitário aceita apenas UUID. O ensaio usa projeto Compose aleatório, rede interna, credenciais descartáveis e nenhuma porta. Sobe apenas o banco e processos temporários. O servidor web, o scheduler de rotinas e o backup periódico não são iniciados. O material age fica em montagem de leitura exclusiva da ferramenta temporária. A chave de recuperação de dados passa por stdin ao verificador.

O ensaio cria uma pasta temporária privada em `$TMPDIR` ou, se essa variável estiver vazia, em `$HOME`. No Docker Desktop, confirme que o Docker tem acesso a esse local, à pasta de cópias e à pasta do kit. A CLI remove a pasta temporária ao concluir.

```mermaid
flowchart LR
    Pair[Par cifrado] --> Signature[Assinatura e identidade age]
    Kit[Kit de recuperação] --> Signature
    Signature --> Hash[Hash de cópia privada imutável]
    Hash --> Stream[age em fluxo]
    Schema[Migração limpa] --> Restore[pg_restore transacional]
    Stream --> Restore
    Restore --> Verify[Constraints e contagens]
    Verify --> AEAD[Sentinela e registros de planejamento]
    Kit --> AEAD
    AEAD -->|Ensaio| Drop[Remover volume temporário]
    AEAD -->|Instalação nova confirmada| New[Reproteger e manter desligada]
```

A ferramenta preserva uma cópia cifrada no tmpfs do utilitário antes da decifragem. O limite atual de 512 MiB desse tmpfs também cobre temporários, portanto deixe folga. O [pg_restore](https://www.postgresql.org/docs/19/app-pgrestore.html) opera em transação única, com `--exit-on-error`, somente dados, sem proprietários e permissões, como migrator sem superusuário. As validações exigem uma linha de proprietário, zero registros de controle excluídos, constraints validadas, abertura da sentinela e autenticação dos registros atuais e históricos de planejamento, das definições de rotina e dos resultados de execução. Compare as contagens exibidas com o esperado para a data da cópia. `Restauração e abertura do cofre verificadas` confirma o ensaio. Quando a origem é a pasta configurada, o comando registra o ID e horário em arquivo privado `verified-*`. A tela não mostra esse resultado separado ainda.

Em falha, confira se o par pertence ao mesmo kit, as versões, permissões e espaço. Tente um par anterior de confiança. Nenhuma falha autoriza ignorar a assinatura. Em interrupção brusca, confira projetos descartáveis remanescentes antes de liberar espaço. Não descarte o volume ativo.

## Trocar de máquina ou promover

Faça primeiro o ensaio acima, inclusive ao migrar entre Mac e Linux. Conserve o banco atual, uma cópia recente verificada e um plano de retorno. Desative o DayByDay antigo com `./daybyday down` antes de iniciar uma nova instalação. A CLI recusa promoção sobre banco existente.

Defina `ORIGEM` como a pasta do par cifrado e `KIT` como a pasta do kit original. Escolha três novas pastas separadas para a configuração, o novo kit (`--new-kit`) e as cópias. O comando exige o ID de confirmação e uma nova frase no terminal. Ele não usa sessão do navegador.

```sh
NOVA="$HOME/.local/share/daybyday-recuperado"
./daybyday restore --promote "$ID" --kit "$KIT" --from "$ORIGEM" \
  --new-home "$NOVA" --new-kit "$HOME/DayByDay/kit-recuperado" \
  --backups "$HOME/DayByDay/recuperado"
export DAY_HOME="$NOVA"
./daybyday doctor
```

A promoção repete a validação em volume novo, conserva a chave de dados e a chave de recuperação do envelope, troca o segredo da máquina, gera novo destinatário age e nova identidade de assinatura. A frase nova reprotege a chave de dados. O acesso via Muse é invalidado. Registre novamente o segundo fator se estiver em uso. A ferramenta recria as definições personalizadas de rotina em estado pausado e mantém o histórico dos resultados. Execuções incompletas passam a canceladas e os comprovantes de autorização antigos perdem validade. Preserve a cópia original para auditoria. Reative cada rotina somente após reconciliar ações externas.

Instale a nova CA de `$NOVA/app/ca.crt` como no [guia de instalação](README.md). Use `./daybyday up`, desbloqueie com a frase nova, confira tarefas e agenda, gere um novo par e ensaie com o novo kit. Para os próximos comandos, ajuste `KIT` para o caminho informado em `--new-kit`. Preserve o kit original para as cópias antigas. Se precisar reverter, pare a instalação recuperada e selecione a configuração anterior por DAY_HOME. Mudanças posteriores à troca não são mescladas. Nunca mantenha ambas ativas.

Falha de promoção deixa o marcador `restoring` em uma instalação bloqueada. Não o apague para iniciar o sistema. Preserve a origem e tente em outros caminhos limpos. Perder o kit e a máquina impede recuperar dados. A troca da frase e a mudança de máquina não revogam cópias antigas. O procedimento atual não substitui a rotação da chave de recuperação.

## Rotação offline da chave de dados

A operação troca a chave que cifra o conteúdo. Conserve a frase atual e o mesmo kit. Se o kit de recuperação foi exposto, essa troca é insuficiente. A chave de recuperação ainda pode abrir o novo envelope e as cópias antigas continuam legíveis com o material correspondente.

1. Reserve espaço para uma cópia nova, um volume temporário e a regravação de todos os registros protegidos. Use um terminal privado e não inicie o aplicativo em outra janela durante a operação.
2. Confira se `DAY_HOME` e `KIT` correspondem à instalação atual. Pare a instalação antes de rotacionar a chave.

```sh
./daybyday down
./daybyday rotate-key --kit "$KIT"
```

3. Aguarde a verificação da cópia prévia. A CLI exige o app parado, gera e autentica um novo par, realiza um ensaio de restauração isolado e só então solicita a frase atual sem eco no terminal. A operação recusa um ID de cópia com mais de 30 minutos, já consumido por uma rotação ou sem sucesso confirmado. O operador verifica a chave da máquina original, a frase e o kit, com exclusão mútua no banco.
4. A transação reprotege os itens de planejamento, o histórico, os nomes e as definições das rotinas e os resultados de execução. O envelope recebe nova revisão, com a mesma frase e a mesma chave de recuperação. A credencial do Muse é invalidada e a auditoria registra a conclusão. Em caso de interrupção antes do commit, o PostgreSQL desfaz todas as alterações. Se houve perda da resposta depois do commit, confirme o resultado antes de repetir. Cada chamada independente da CLI cria uma cópia própria.
5. Depois do sucesso, execute `./daybyday up`, desbloqueie com a frase atual, confira tarefas, histórico e rotinas. Enfileire nova cópia e faça outro ensaio com o mesmo kit. Reconecte o Muse somente se desejar.

O ensaio nativo introduz um registro de rotina corrompido depois do backup. Verifica o rollback dos itens, histórico e envelope, corrige a falha no ambiente descartável, faz a rotação e recusa repetição com a mesma cópia.
