# Mudar um comportamento

1. Descreva a jornada atual, exemplo sintético, o que muda, o que permanece e como desfazer. Identifique o módulo que pode escrever o dado.
2. Modele o efeito de concorrência, bloqueio durante operação, repetição, alteração direta no banco e recuperação de uma versão antiga. Se houver saída externa, defina destinatário, consentimento, limite e reconciliação.
3. Atualize as regras puras, testes de domínio e entidades de estado. Registre a mudança de schema e do contexto autenticado. Planeje leitura de dados antigos e ensaio com a chave de recuperação.
4. Ajuste DTO, validação, handlers, transação e tipo de resposta. Mantenha erros estáveis, projeção paginada e filtros sobre metadados permitidos. Atualize o catálogo MCP e a autorização somente se necessário.
5. Regenere OpenAPI e o cliente. Verifique texto em pt-BR e en-CA, campos facultativos, carregamento, falha, confirmação, desfazer, foco e retorno de aba. Teste dados hostis como texto.
6. Execute o [guia](execution-guide.md). Revise diff, lockfiles, segredos, origem dos binários e evidência por ambiente. Atualize o índice, guia canônico, decisões e [estado](implementation-status.md) sem misturar simulação com ativação.
