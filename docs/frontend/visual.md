# Revisão de interface

Verificação em Linux amd64 com dados fictícios e Playwright 1.66.1. A matriz do [teste do Portal](../../apps/portal/tests/portal.spec.ts) passou em Chromium, Firefox e WebKit. São 21 casos, sete por navegador. Os testes interceptam a API durante o preview. A validação com Kestrel e PostgreSQL é [separada](../../apps/portal/scripts/live.mjs) e usa perfis temporários do Firefox com validação TLS.

| Cenário | Evidência local | Limite |
|---|---|---|
| 360, 768 e 1440 px | Capturas de bloqueio, Hoje, editor, agenda, rotinas e cópias. Nenhuma rolagem horizontal no documento. Revisão visual por amostragem | 768 usa tema escuro. Os demais usam tema claro |
| Teclado e foco | Enter captura, Esc fecha, o foco retorna ao título e Ctrl + K abre a busca com foco | Uma falha de foco após o fechamento foi corrigida com restauração antes da desmontagem |
| Legibilidade | Testes de 11 pares de cores de texto em tema claro e escuro. Conflitos e atraso incluem texto | Verificação parcial de WCAG 2.2 AA. Não constitui certificação de acessibilidade |
| Ampliação | Fonte raiz a 200% em 720 por 450 px, conteúdo sem transbordamento horizontal | Não substitui uma sessão manual com zoom nativo do navegador |
| Privacidade | Texto com marcação inerte, ausência da sentinela em Web Storage, bloqueio entre abas e durante resposta pendente | A expiração é simulada no transporte de teste. O evento de retorno pelo histórico é sintético. Não comprova limpeza forense da memória |
| Fluxo local | Conclusão, desfazer, edição, busca local sem colocar a consulta na URL, detecção de eventos sobrepostos | O teste de componente usa jsdom. Os fluxos externos não usam credenciais reais |

As duas imagens abaixo saíram da matriz com dados sintéticos. O restante das capturas é temporário em `apps/portal/test-results`.

![Cofre bloqueado em viewport de 360 pixels](locked.png)

![Hoje em 1440 pixels com um prazo vencido, uma prioridade alta e dois eventos em conflito](today.png)

## Como revisar mudanças

1. Rode os [comandos do Portal](README.md) e compare a pasta de resultados com os exemplos. Faça capturas apenas em instalação de teste com dados fictícios.
2. Alterne o tema do sistema, reduza o movimento e confira o zoom real a 200%. Use apenas o teclado para alternar o idioma, abrir a navegação, editar, salvar, voltar e bloquear.
3. Leia a sequência de títulos, botões, avisos e validações com Orca ou VoiceOver. Confira se o cadeado continua disponível em cada janela. O leitor de tela e um Mac físico não foram validados neste ambiente.
4. Para uma verificação manual de suspensão, deixe o editor aberto em duas abas, suspenda a máquina por mais que o limite e retorne. Confirme a exigência da frase antes de qualquer nova leitura. Não use dados pessoais para esse ensaio.

## Segundo fator

O [ensaio opcional](../../apps/portal/live.sh) usa Chromium no Linux, além de Firefox. A CA descartável entra apenas nos bancos NSS do diretório de teste usado como HOME do processo Chromium. O [teste de WebAuthn](../../apps/portal/scripts/second-factor.mjs) usa o autenticador virtual CTAP2 com armazenamento de credencial descobrível e verificação de usuário. A sequência cobre cadastro após validar a frase, bloqueio, recusa de acesso sem a resposta do autenticador, desbloqueio com os dois fatores, remoção do segundo fator e novo desbloqueio com a frase. A verificação física com chave USB, biometria ou autenticador de plataforma em um Mac fica pendente. Os [testes do Portal](../../apps/portal/tests/portal.test.tsx) também verificam a recusa de RP diferente de localhost ou de um pedido sem verificação obrigatória do usuário.

## Resultado do ensaio HTTPS

Em 17/12/2026 no Linux amd64, o ensaio de [tests/native.sh](../../tests/native.sh) com o Portal compilado, Kestrel e PostgreSQL local passou nas duas etapas. Firefox desbloqueou, capturou uma tarefa, simulou uma rotina com recibo novo, recusou acesso em outro perfil e confirmou o bloqueio entre abas. Chromium cadastrou o autenticador virtual, confirmou HTTP 401 com a frase sem a resposta do segundo fator, abriu o cofre com os dois fatores, removeu o cadastro e voltou a abrir com a frase. A instalação de teste e a confiança da CA foram temporárias. O Docker e as contas dos provedores não participam desse ensaio nativo.

Também passaram os seis testes Vitest, a verificação dos 266 pares pt-BR e en-CA, lint, tipos, build e a comparação do código gerado com o esquema OpenAPI. A instalação limpa pelo lockfile e a auditoria npm retornaram zero vulnerabilidades conhecidas naquela consulta.
