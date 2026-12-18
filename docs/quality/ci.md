# Verificação contínua

O [workflow](../../.github/workflows/verify.yml) usa `contents: read`, checkout sem credencial persistente e ações fixadas nos SHAs completos das versões indicadas. Não há upload de logs, certificados, capturas ou cópias. Nenhuma conta de provedor participa dos testes. A política segue a [referência de segurança do GitHub](https://docs.github.com/en/actions/reference/security/secure-use).

| Gatilho | Verificações |
|---|---|
| Pull request, push em main ou manual | Linux com restore bloqueado e auditoria NuGet, build Release, xUnit, formatação, testes de infraestrutura, npm ci, lint, traduções, tipos, componentes, build, auditoria npm e Trivy para segredos no checkout |
| Push em main ou manual | PostgreSQL 19.0 compilado no runner, age 1.4.0, Playwright nas três engines com fixtures, ensaio HTTPS nativo com Firefox e Chromium, restauração isolada e construção das três imagens para análise de vulnerabilidades |
| Manual | Ensaio Docker Compose e validação .NET e Portal em runner macOS 15 |

No GitHub, após publicar o workflow de forma autorizada, abra **Actions → DayByDay → Run workflow** sobre uma revisão confiável. Confira os jobs individualmente. O job macOS não executa Docker Desktop. O ensaio Docker cria apenas dados sintéticos e usa a porta 7443 do runner. Uma falha ao baixar dependências ou dados de vulnerabilidade torna o teste inconclusivo e bloqueia o job.

A varredura de segredos examina a árvore atual com [Trivy](https://trivy.dev/docs/latest/target/filesystem/) e mantém o relatório no diretório temporário do runner. Se falhar, reproduza com `trivy fs --scanners secret --exit-code 1 .` em terminal privado, investigue e revogue eventuais segredos vazados. Não imprima achados em comentários públicos. A auditoria de imagens exige que a base de vulnerabilidades esteja disponível e falha para gravidades HIGH e CRITICAL. Reavalie pacotes, hashes, SHAs e imagens a cada atualização. A compilação do PostgreSQL no runner usa a mesma versão principal dos clientes e do servidor.

Verificação local em Linux incluiu sintaxe com actionlint 1.7.12 e varredura de segredos com Trivy 0.77.0 sobre o código presente durante a revisão, sem dependências instaladas ou artefatos de build. Não houve achados nesse recorte. O workflow não foi enviado nem executado no GitHub. O ensaio de imagens e o job macOS continuam sem evidência de execução.
