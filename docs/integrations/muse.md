# Muse da Meta

O [programa Meta AI Connectors](https://dev.meta.ai/products/connectors) descreve acesso antecipado e vinculação de conta por OAuth. Isso não comprova que o Muse de uma conta específica aceite um servidor local com Bearer. Não houve login na Meta nem alteração de conta. O teste com cliente de referência do DayByDay não é validação do Muse.

Em uma sessão pessoal autorizada, confira se há conector personalizado e se ele roda **no computador**. Verifique Streamable HTTP, confiança da CA local, header Bearer protegido e suporte a loopback. Só se todos forem suportados, use o [procedimento de leitura](mcp.md), confira o resumo e teste a revogação. Se faltar qualquer requisito, deixe desconectado e revogue o token. O provedor pode receber contagens e data caso você as forneça ao cliente.

Para um conector hospedado na nuvem, localhost aponta para outra máquina. O perfil remoto fica indisponível. O projeto não instala túnel nem emissor OAuth. Uma implementação futura precisará de ingresso HTTPS autenticado que permita só MCP e metadados OAuth indispensáveis, redirects exatos, PKCE, emissor, audiência, validade e escopo. O proprietário concede e revoga no canal local. Todo o restante, inclusive UI, REST, OpenAPI e banco, deve continuar privado.
