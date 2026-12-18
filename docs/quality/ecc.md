# Revisão ECC

Referência da Limaple em docs/ecc-practices.md, ecc-applicability.md, ecc-skill-inventory.csv e ecc-visual-ux-review.md. Versão ecc-universal 2.2.3, [commit 4adeee6732a12d1540f49a4d50a38ce8c97f9a53](https://github.com/affaan-m/ECC/tree/4adeee6732a12d1540f49a4d50a38ce8c97f9a53). Conferimos a árvore upstream via GitHub e a contagem de 328 arquivos skills/**/SKILL.md. A triagem usou o inventário da Limaple. A seleção abaixo teve estrutura consultada diretamente nessa revisão. Nenhuma instalação global, execução automática do pacote ou cópia do catálogo. Não se afirma leitura integral de 328 guias.

| Seleção examinada | Adoção | Evidência e limite |
|---|---|---|
| dotnet-patterns | Async, cancelamento, DI, validação e EF em Planning | Restore, build e xUnit. Serviços de infraestrutura também usam Npgsql diretamente |
| react-patterns e react-testing | Hooks, composição, formulários, queries por papel, limites de entrada | Testes Vitest e lint |
| postgres-patterns | Índices de paginação, SCRAM, papéis e transações | Ensaio real nativo, sem benchmark de índices em escala |
| docker-patterns | Imagens por digest, privilégios mínimos, redes, volumes, contexto de build | Compose config, testes de utilitário e [ensaio de recuperação](../verification.md) no Docker Desktop para Linux |
| e2e-testing | Perfis descartáveis e fixtures | Playwright do Portal e ensaio HTTPS separados |
| frontend-a11y | Controles semânticos, foco, teclado, movimento e temas | [Revisão de interface](../frontend/visual.md). Leitor de tela presencial pendente |
| security-review | Segredos, origens, cifragem, revisão do caminho de recuperação, testes negativos | [Modelo](../security/daybyday-threat-model.md), Trivy e testes sintéticos. Sem auditoria externa |
| tdd-workflow | Comportamento verificável por camada, regressões reproduzíveis | A suíte foi criada durante a implementação. Não se reivindica TDD estrito nem cobertura percentual |

A revisão de código incluiu o caminho de recuperação, permissões de montagem, validação do destino do kit, publicação de rede e tratamento de erros antes do merge local. As correções incluem restauração sem descartar rotinas, limite da API MCP, verificação de revisão e rollback da rotação de dados. Os itens de marketing, SaaS, infraestrutura de outro provedor, dispositivos móveis nativos e agentes autônomos não foram adotados. Veja [verificação](../verification.md).
