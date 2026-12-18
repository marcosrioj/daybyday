# Portal pessoal

O host HTTPS serve a compilação local de [apps/portal](../../apps/portal/). O navegador acessa o mesmo host para REST e SignalR. Não há dependências de CDN, login externo, analytics nem service worker. A rotina diária permanece disponível sem conexão externa, enquanto o servidor e o PostgreSQL estiverem ativos.

## Primeiro uso

1. Conclua a instalação descrita no [guia](../README.md). Abra o endereço HTTPS local confiável. Em **Criar meu cofre**, informe o código do terminal, o valor do arquivo `key` do kit e uma frase secreta forte de 16 a 256 caracteres. Confira a frase. O arquivo `identity` pertence exclusivamente à recuperação offline.
2. Na página **Hoje**, selecione **Conferir pasta de backups** e confira o caminho do host. Use **Fazer backup agora**. Acompanhe o estado. Em **Ensaiar recuperação**, escolha a cópia e siga o roteiro para verificar a assinatura e testar a restauração no terminal. O Portal não recebe a identidade age. Os testes do arquivo e de recuperação são separados do estado de produção da cópia.
3. Volte a **Hoje**. Escreva em **Nova tarefa** e pressione Enter para salvar a tarefa para o dia exibido. Na **Caixa de entrada**, a mesma operação deixa a tarefa sem data. Abra o título para editar. O campo de horário é opcional. Em **Tarefas**, filtre por lista e estado. O controle circular conclui ou reabre a tarefa. Para tarefas sem recorrência, use **Desfazer** após concluir ou adiar. O histórico anterior fica no editor.
4. Abra **Agenda** para criar eventos locais. Deixe o horário em branco para eventos de dia inteiro. Ao reservar tempo a partir de uma tarefa, confira o novo evento e salve. O título é copiado, sem vínculo vivo. Alterar um evento recorrente afeta a série inteira. Em tarefas, a primeira conclusão avança a recorrência no servidor. Arquive a tarefa ativa para interrompê-la.
5. Em **Rotinas**, clique em **Simular** e confira o resultado em **Execuções**. Edite uma rotina para escolher uma frequência, horário, fuso ou cron avançado. Verifique os cinco próximos horários antes de ativar. **Executar agora** pede confirmação. Reagendamentos propostos ficam em **Execuções → Aguardando aprovação**. Confira cada data antes de aprovar.
6. Em **Configurações**, ajuste o idioma, o fuso do Portal e os minutos de inatividade. Use o cadeado para fechar o cofre em todas as abas. Os processos do host continuam. A seção **Integrações** explica os testes opcionais em terminal. Nenhum provedor é vinculado por essa seção. **Muse · MCP** permite autorizar, rotacionar ou revogar uma chave local de leitura após reautenticação.

## Contrato e manutenção

- [src/app](../../apps/portal/src/app/) associa a navegação à sessão. [src/domains](../../apps/portal/src/domains/) reúne segurança, planejamento, automação e configurações. [src/providers](../../apps/portal/src/providers/) coordena a linguagem, as consultas e o ciclo da sessão. [shared](../../apps/portal/src/shared/) agrupa layout, controles, constantes, tipos, datas e invalidação em tempo real.
- Para acompanhar uma criação, veja `Capture` em [rows.tsx](../../apps/portal/src/domains/planning/rows.tsx), `createItem` em [items.ts](../../apps/portal/src/domains/planning/items.ts) e `saveItem` no [cliente HTTP](../../apps/portal/src/platform/api.ts). Cada tentativa reutiliza o UUID do rascunho enquanto o título não muda. POST cria com versão inicial e PUT exige a versão lida. A escrita devolve o ID. TanStack Query atualiza os dados por leitura separada. Um conflito 409 pede revisão.
- Os eventos SignalR não transportam títulos ou texto de notas. Uma notificação dispara a invalidação. A releitura HTTP continua sendo a fonte de dados. A busca considera páginas carregadas de 200 registros, incluindo notas e descrições. Use **Carregar mais** antes de procurar dados antigos. A agenda e a lista de tarefas também dependem das páginas carregadas.
- `react-intl` formata datas e horas no fuso configurado. A preferência inicial é pt-BR e America/Vancouver. `t("Salvar", "Save")` carrega o par traduzido em código. A análise da árvore TypeScript exige as duas variantes em cada chamada. Mensagens da interface usam o mesmo mecanismo. Nomes e resumos das rotinas produzidos no servidor podem ficar em português. Entradas privadas são renderizadas como texto.
- O navegador persiste apenas as preferências `dbd.locale` e `dbd.zone`. O bloqueio limpa o cliente de consultas, desmonta os formulários, fecha conexões e aborta solicitações. Quando a aba fica oculta, o conteúdo é encoberto até verificar a sessão na volta. O navegador e o coletor de lixo não garantem apagamento físico da memória. Se o bloqueio remoto não for confirmado, verifique o serviço e use o comando local de bloqueio.

## Revisão de referências

| Origem e revisão local | Exemplo observado | Decisão para esta instalação | Verificação |
|---|---|---|---|
| Querify `c4b753f77641529bdbc0c8c40de36fb7c1dbaabd`, docs/frontend/architecture/portal-app.md e portal-app-ui-prompt-guidance.md, apps/portal/src/shared/layout/page-layouts.tsx | Toolbar com um título, ListLayout com filtro, DetailLayout com painel secundário e SettingsLayout | [Layouts próprios](../../apps/portal/src/shared/layout/page-layouts.tsx) com drawer abaixo de xl e grade que vira coluna. Um proprietário dispensa seletor de tenant | Teste de navegação em 360, 768 e 1440 px |
| Mesmo SHA, portal-localization.md, portal-getting-started-guidance.md e package.json | Formatação pelo fuso explícito, catálogo do Portal, orientação de próximo passo | Idiomas limitados a dois, preferência do navegador, sem perfil de terceiros. Botão de conferência da pasta no primeiro acesso | Testes de idioma, horário inexistente e recorrência |
| Marcos Lima `fc17d2300182d43e825e6263256b075e0c3d27fd`, src/sass/style.scss, mixins.scss, base.scss, header.scss, buttons.scss e dark.scss, src/components/layouts/Header.js | Rubik, títulos 700, corpo 16 px, navegação escura, botões arredondados, menu móvel | [Tokens](../../apps/portal/src/css/app.css) e navegação reimplementados. Rubik local sob [OFL 1.1](../../apps/portal/public/Rubik-OFL.txt) evita fontes remotas. Botão de ação escuro no modo claro, texto escuro sobre dourado no modo escuro | Testes de contraste, foco e temas |

## Verificar localmente

Use Node 24.15.0 e npm 11.12.1. A [linha oficial do React](https://react.dev/versions) é 19.3. O lock fixa React e React DOM em 19.3.1, Vite 8.4.4, Tailwind 4.3.5, SignalR 11.0.0 e TypeScript 5.9.3. O gerador openapi-typescript 7.13.0 exige TypeScript 5.x. A resolução estrita recusou TypeScript 6.0.3 com essa versão do gerador.

```sh
cd apps/portal
npm ci --strict-peer-deps
npm run lint
npm run locales:check
npm run typecheck
npm test
npm run build
npm audit --audit-level=high
npx --no-install playwright install chromium firefox webkit
npm run e2e
```

Os testes iniciam o preview apenas em loopback e interceptam as URLs de API com dados sintéticos. O preview serve para testes. Para uso real, abra a instalação HTTPS. Os navegadores exigem bibliotecas locais compatíveis. O workflow Linux também instala as dependências de sistema em runner descartável.

O ensaio nativo com o host usa dois perfis Firefox no diretório temporário do próprio teste e `certutil` de NSS para confiar apenas na CA criada pelo ensaio. A partir da raiz, com o backend em Release e os pré-requisitos do [ensaio](../../tests/native.sh), execute `ASPNETCORE_WEBROOT="$PWD/apps/portal/dist" DAY_BROWSER_TEST="$PWD/apps/portal/live.sh" tests/native.sh`. Nenhuma exceção de TLS é necessária.

Consulte a [revisão visual](visual.md) para evidências e limites.

### Atualizar o contrato

Com a solução compilada, execute na raiz `DAY_EXPORT_SCHEMA="$PWD/docs/backend/openapi.json" tests/native.sh`. O teste consulta o documento OpenAPI em sessão autenticada de dados sintéticos. Inspecione o diff de [openapi.json](../backend/openapi.json). Em `apps/portal`, execute `npm run api:generate` e `npm run typecheck`. O [arquivo gerado](../../apps/portal/src/platform/openapi.ts) alimenta os tipos de leitura e os contratos de escrita. O [mapeamento da interface](../../apps/portal/src/shared/types/contracts.ts) restringe enums, números e campos de leitura conforme o que o servidor emite. As respostas anônimas de sessão e perfil têm tipos locais. Mantenha geração, implementação e testes sincronizados.

## Verificação em duas etapas

Abra **Configurações → Segurança → Segundo fator**. O [guia de WebAuthn](../security/webauthn.md) contém o passo a passo de preparação, cadastro, revogação e recuperação. O [adaptador do navegador](../../apps/portal/src/platform/webauthn.ts) verifica o RP local e exige verificação do usuário antes de converter as opções de [cadastro](https://developer.mozilla.org/en-US/docs/Web/API/PublicKeyCredential/parseCreationOptionsFromJSON_static) e autenticação. O Portal [envia a resposta em JSON](https://developer.mozilla.org/en-US/docs/Web/API/PublicKeyCredential/toJSON) e não grava a credencial no armazenamento da página.
