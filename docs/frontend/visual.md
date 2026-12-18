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
