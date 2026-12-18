# Manutenção reproduzível

Comece por `git status -sb`. Confira a [matriz](verification.md), a propriedade do dado e o [playbook](behavior-change-playbook.md). Use uma pasta de trabalho separada da sua instalação. O SDK e as bibliotecas do Portal estão fixados. Na primeira instalação o restore requer rede. Node 24.15.0 é usado no build.

```sh
dotnet restore DayByDay.slnx --locked-mode
dotnet build DayByDay.slnx -c Release --no-restore
dotnet test DayByDay.slnx -c Release --no-build
dotnet format DayByDay.slnx --verify-no-changes --no-restore
python3 tests/docs.py
python3 -B devops/local/docker/test_ops.py
cd apps/portal
npm ci --strict-peer-deps
npm run api:generate
npm run lint
npm run locales:check
npm run typecheck
npm test
npm run build
npx --no-install playwright install chromium firefox webkit
npm run e2e
```

## Fluxo nativo descartável

Volte à raiz. Em Linux sem root, disponibilize binários do PostgreSQL 19.0 (initdb, pg_ctl, psql, createdb, pg_dump e pg_restore), age e age-keygen 1.4.0, OpenSSL 3, curl, Python 3 e NSS certutil no PATH. A [CI](../.github/workflows/verify.yml) inclui o procedimento de compilação com hashes. Libere 7443 e 55439 parando apenas instâncias de teste conhecidas. O ensaio leva pelo menos uma passagem de minuto. Ele cria credenciais voláteis, um cluster com SCRAM, CA temporária e um banco de recuperação separado. O teste não lê credenciais do proprietário.

```sh
ASPNETCORE_WEBROOT="$PWD/apps/portal/dist" DAY_BROWSER_TEST="$PWD/apps/portal/live.sh" tests/native.sh
```

Sem essas duas variáveis, `tests/native.sh` exercita REST, MCP e recuperação sem navegador. Para atualizar o contrato, use `DAY_EXPORT_SCHEMA="$PWD/docs/backend/openapi.json" tests/native.sh`, gere os tipos com `npm run api:generate` no Portal e revise o diff. Não incorpore exemplos pessoais. Interrupções podem deixar uma pasta temporária privada. Antes de descartá-la, confira o processo e o caminho gerados pelo teste.

## Compose em estação descartável

Com Docker funcionando e sem serviço real em 7443, execute `python3 -B devops/local/docker/test-compose.py` em um ambiente limpo. O teste cria e exclui apenas seu projeto aleatório, com volume temporário. Consulte [CI](quality/ci.md) sobre controles de PR, ensaio completo e varredura. Não publique artefatos contendo dados, diagnósticos de produção ou chaves.
