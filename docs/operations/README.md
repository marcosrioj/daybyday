# Instalação e operação local

O DayByDay usa três contêineres permanentes. O Portal e a API ocupam o mesmo host. O PostgreSQL e o serviço de cópias não publicam portas. Só a porta TCP 7443 de 127.0.0.1 chega ao listener HTTPS 8443 do Kestrel. Os três compartilham a rede interna. Somente o app participa também da rede bridge `portal` para publicação IPv4 em loopback. A escolha considera o uso de um gateway pelo [driver de rede do Docker](https://github.com/moby/moby/blob/master/daemon/libnetwork/drivers/bridge/bridge_linux.go). O roteamento de saída com mascaramento IP está desligado nessa bridge. Isso **não equivale a um firewall de saída**. Endereços acessíveis pela própria rede ou via rotas do host ainda podem ser alcançáveis. O host do produto não inclui o módulo de provedores nem configura clientes HTTP externos. As ferramentas que falam com provedores funcionam separadamente sob demanda.

O fluxo Docker tem um ensaio automatizado pendente de execução com daemon acessível. Veja a [matriz de evidências](../verification.md) antes de colocar dados pessoais. A operação das cópias com PostgreSQL nativo foi exercitada separadamente.

## Preparar a máquina

1. Use um contexto Docker local por socket Unix. A CLI bloqueia contextos TCP e SSH. Use uma conta local exclusiva, sem compartilhamento da sessão, com bloqueio de tela e disco cifrado. Restrinja o acesso ao Docker a administradores de confiança. Quem controla o daemon pode ler os segredos montados.
2. Use Linux ou macOS em amd64 ou arm64, shell POSIX, Python 3.10 ou mais recente, OpenSSL 3 e Docker Engine 28 ou superior com Compose v2 recente ou v5 e BuildKit. O limite de versão do Engine evita [uma ressalva anterior da publicação em loopback](https://docs.docker.com/engine/network/port-publishing/). O build inicial baixa imagens, pacotes, Rubik e ferramentas. A execução diária local dispensa login externo.
3. No Linux, use uma conta sem root com acesso ao daemon local. O perfil atual depende de UID/GID correspondentes nas montagens. O diagnóstico recusa a modalidade [rootless](https://docs.docker.com/engine/security/rootless/) com remapeamento até existir suporte validado a ACL. Não conceda acesso a todos para contornar uma falha.
4. No macOS, inicie o Docker Desktop. Confirme em Settings → Resources → File Sharing que as pastas escolhidas para dados, cópias e mídia de recuperação estão acessíveis quando necessárias. Use uma versão atual do Python e coloque o OpenSSL 3 antes do LibreSSL no PATH. Confirme com `openssl version`. A execução em Mac ainda precisa de validação.
5. Prepare uma mídia removível cifrada, por exemplo APFS cifrado no Mac ou LUKS no Linux, com permissões POSIX preservadas. O kit contém segredos legíveis quando o dispositivo está montado. A pasta pai do kit precisa existir. Se a mídia e a instalação aparecerem no mesmo sistema de arquivos, a CLI interrompe a operação para confirmação explícita. Confira a montagem. Cancele se o destino estiver no disco de uso diário. Guarde outra cópia protegida em local físico separado. Nunca coloque o kit em Git, pasta compartilhada, nuvem ou computador de uso diário.
6. Escolha três caminhos absolutos canônicos, separados, de sua propriedade, sem links simbólicos. O diretório de configuração padrão é `$HOME/.local/share/daybyday`, selecionável por `DAY_HOME`. A pasta de cópias sugerida é `$HOME/DayByDay/backups`. As pastas devem ser novas ou vazias na primeira instalação, com modo 0700 e arquivos 0600. Verifique ausência de sincronização automática. O programa só reconhece nomes comuns de pastas sincronizadas.

## Configurar e abrir

Execute na raiz do projeto. Substitua o exemplo de montagem por uma mídia cifrada real. Use um terminal privado sem registro da sessão.

```sh
./daybyday doctor
./daybyday setup --kit "/Volumes/Offline/Kit DayByDay" --backups "$HOME/DayByDay/backups" --hours 6
```

No Linux, um exemplo de caminho para o kit é `/media/usuario/Offline/Kit DayByDay`. O diagnóstico mostra a arquitetura, porta, versões, certificado e, após configuração, o espaço e a prova de montagem. O setup cria uma instalação com identificador aleatório. Usa apenas arquivos protegidos, sem segredos nos argumentos ou em arquivos .env. O serviço de cópias grava um marcador temporário e o app precisa conseguir lê-lo sem permissão de escrita. Repetir o setup preserva a configuração e não apresenta a prova novamente. Se a primeira execução falhar antes de emitir a prova, preserve a pasta e use uma nova instalação vazia em outro caminho.

**Guarde a prova de posse exibida uma vez.** Abra o arquivo `key` da mídia em um leitor local confiável e sem histórico. Use esse valor apenas ao criar o cofre. O arquivo `identity` pertence exclusivamente à recuperação.

### Confiar no HTTPS

O setup cria uma autoridade local única, emite um certificado para localhost válido por 180 dias e descarta a chave privada da autoridade. Compare a impressão digital SHA-256 da CA com a exibida no terminal antes de confiar nela. Importe somente `app/ca.crt` da configuração. Não aceite a tela de exceção de certificado.

- Em Linux com Firefox, entre em Configurações → Privacidade e Segurança → Certificados → Ver certificados → Autoridades → Importar. Selecione a CA, confira o nome DayByDay Local e a impressão digital, marque confiança para identificar sites e reinicie o navegador. Para desfazer, remova só essa CA no mesmo painel. Em máquinas administradas, confira a [documentação da distribuição](https://ubuntu.com/server/docs/how-to/security/install-a-root-ca-certificate-in-the-trust-store/) antes de optar por confiança para todo o sistema.
- Em macOS, importe o certificado no chaveiro de início de sessão em Acesso às Chaves. Abra a CA importada, confira a impressão digital e [ajuste a confiança](https://support.apple.com/guide/keychain-access/change-the-trust-settings-of-a-certificate-kyca11871/mac) para SSL. Feche e confirme localmente. Exclua essa CA do chaveiro para desfazer. O Firefox pode exigir a importação em seu próprio perfil.

```sh
./daybyday up
./daybyday status
```

O comando `up` confere o HTTPS com a CA local e exige que a API de sessão responda antes de imprimir a URL. Se houver falha, verifique pelo `status` se o Docker publicou a porta apenas em 127.0.0.1. A publicação ainda precisa de ensaio nos dois sistemas. Não amplie a interface de escuta no host para contornar a falha.

Abra [https://localhost:7443](https://localhost:7443). Na primeira tela, informe a prova, uma frase exclusiva com pelo menos 16 caracteres e o valor de `key`. O servidor confere o material de recuperação abrindo uma sentinela. Remova a mídia, descarte a prova e adicione uma tarefa fictícia. Reinicie com `./daybyday down` e `./daybyday up`. A primeira tela deve voltar bloqueada e a tarefa deve persistir depois do desbloqueio. Faça já um [ensaio de restauração](recovery.md).

### Operação diária

| Comando | Resultado esperado |
| --- | --- |
| `./daybyday doctor` | Exibe condições locais sem ler registros de negócio. A porta ocupada é normal durante o uso. |
| `./daybyday status` | Mostra os serviços e até cinco pedidos recentes quando o banco está funcionando. |
| `./daybyday lock` | Enfileira bloqueio para o host processar na próxima verificação. Use também o controle da tela. |
| `./daybyday backup` | Enfileira um ID. Se só o app tiver parado, o utilitário continua processando o pedido. |
| `./daybyday down` | Remove os contêineres e a rede do projeto, preservando o volume e as cópias. |

Fechar o navegador conserva os serviços e os prazos de bloqueio. O Compose usa `unless-stopped`. Pode-se habilitar a abertura do Docker ao iniciar a sessão nas opções do Desktop. Nenhum ajuste de inicialização do sistema é feito pela ferramenta. Após suspensão, o utilitário consulta o último sucesso e recupera uma janela perdida. Se o computador ou Docker estiver desligado não haverá execução.

## Manutenção, incidentes e retirada

- **Renovação de TLS.** Execute `./daybyday down`, remova a confiança anterior e use `./daybyday renew`. Confirme no terminal, confira a nova impressão digital com `openssl x509 -in "$HOME/.local/share/daybyday/app/ca.crt" -fingerprint -sha256 -noout`, importe a nova CA e execute `./daybyday up`. Ajuste o caminho se escolheu outro DAY_HOME.
- **Atualização.** Faça uma cópia e valide um ensaio antes de mudar versão. Preserve a revisão antiga, imagens e configuração. Os Dockerfiles em [devops/local/docker](../../devops/local/docker/) fixam os índices multiarch por digest. Revalide os índices, arquiteturas e hashes do age ao atualizar. Os pacotes auxiliares Python e OpenSSL da imagem são instalados pelo apt da base, sem snapshot congelado. Após atualizar o código, execute `./daybyday down`, `./daybyday build`, `./daybyday up` e confira diagnóstico e tarefa sentinela. Em caso de falha sem migração incompatível, volte à revisão anterior e refaça o build. Para migração incompatível, ensaie a recuperação em instalação separada.
- **PostgreSQL.** Na [imagem oficial](https://hub.docker.com/_/postgres), o volume 19 fica em `/var/lib/postgresql`, com dados em `19/docker`. Não troque o major sobre esse volume. Teste uma migração isolada com ferramentas compatíveis e validação da aplicação antes de planejar o corte. A recuperação atual exige o mesmo major e as quatro versões de schema reconhecidas. O script de inicialização instala as regras [SCRAM e HBA](../../devops/local/docker/pg_hba.conf) e os [papéis](../../devops/local/docker/roles.sql). Trocar arquivos de senha não muda senhas no banco já iniciado.
- **Incidente.** Bloqueie e pare os serviços, preserve o par cifrado e investigue em máquina íntegra. Se a chave de assinatura foi exposta, não confie em pares posteriores. Se o kit foi exposto, a troca da frase não protege cópias antigas. Revogue acessos externos diretamente no provedor. Não conceda permissões extras para contornar corrupção, falha de montagem ou disco cheio.
- **Remoção.** Após ensaio em outra máquina, use `down`, remova a CA e confirme o identificador do projeto no arquivo local config.json. Apague o volume desse projeto apenas quando decidir descartar sua instalação. Descarte a configuração, a mídia e cada cópia separadamente conforme a política desejada. Exclusões locais não atingem arquivos remotos ou cópias antigas.
