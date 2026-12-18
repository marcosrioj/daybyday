# DayByDay

Organizador pessoal local para Linux e macOS. Tarefas, eventos, notas e rotinas funcionam sem conta externa. O Portal e a API compartilham o host .NET. PostgreSQL e um serviço de backup cifrado completam o Compose.

**Em validação.** O fluxo local foi exercitado no Linux com PostgreSQL nativo e Docker Desktop. Antes de usar dados reais, confira a [matriz de testes e limitações](docs/verification.md) e ensaie a recuperação. As integrações externas são ferramentas opcionais em terminal.

## Início rápido

Use uma conta sem root, Docker Engine 28+ ou Desktop com Compose, Python 3.10+ e OpenSSL 3. Para proteger a instalação, prefira um disco cifrado. A primeira compilação precisa de rede.

Em `--kit`, informe o caminho absoluto de uma pasta privada, nova ou vazia, para as chaves de recuperação. Ela pode ficar no mesmo disco da instalação, separada da configuração e dos backups. Você escolhe onde guardar o kit e como protegê-lo.

```sh
./daybyday doctor
./daybyday setup --kit "$HOME/DayByDay/kit" --backups "$HOME/DayByDay/backups"
```

Guarde a prova temporária e confira a impressão digital. [Instale a CA local](docs/operations/README.md#confiar-no-https) e execute `./daybyday up`. Abra [localhost](https://localhost:7443), crie o cofre e registre uma tarefa fictícia. Em Rotinas, escolha Simular. Acompanhe em Execuções.

```sh
./daybyday status
./daybyday backup
./daybyday lock
./daybyday down
```

Aguarde a conclusão da cópia e faça o [ensaio de recuperação](docs/operations/recovery.md) antes de parar os serviços. O comando down preserva o volume. Consulte o [índice](docs/README.md) para operação e desenvolvimento.
