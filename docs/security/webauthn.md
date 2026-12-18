# Segundo fator local com WebAuthn

O segundo fator começa desligado. Depois de ativado, cada desbloqueio exige a frase secreta e a confirmação em um autenticador. O autenticador não conhece a frase nem decifra a chave de dados. O servidor exige assinatura válida e verificação do usuário, como biometria local ou PIN do dispositivo.

## Preparar e ativar

1. Antes de ativar, confirme que tem acesso ao kit de recuperação, gere uma cópia recente e ensaie a restauração. Se perder o autenticador, precisará do kit e de uma cópia válida para criar uma nova instalação. Alterações posteriores à última cópia podem se perder.
2. No Linux ou macOS, abra **https://localhost:7443** com o certificado local confiável, em um navegador atualizado que ofereça [WebAuthn com suporte a JSON](https://developer.mozilla.org/en-US/docs/Web/API/PublicKeyCredential/toJSON). Não troque o domínio por um endereço IP. Use um autenticador com suporte a credencial detectável e verificação do usuário. Se a política do seu gerenciador permitir sincronização de chaves, essa credencial poderá ser sincronizada. Para manter tudo fora da nuvem, use um autenticador físico compatível ou um gerenciador configurado exclusivamente no dispositivo.
3. Desbloqueie o cofre. Nas **Configurações**, encontre **Segundo fator · WebAuthn**, digite a frase e pressione **Ativar segundo fator**. Selecione o autenticador e confirme com PIN ou biometria. A instalação aceita uma credencial de cada vez.
4. Aguarde o bloqueio do cofre após a mudança. Para testar, informe a frase e confirme o pedido do navegador. Verifique em **Configurações** que o segundo fator aparece ativado. Bloqueie de novo e cancele a próxima solicitação no autenticador. A tela deve continuar bloqueada.
5. Para remover ou trocar, use **Desativar segundo fator** com frase e confirmação no autenticador atual. A sessão é encerrada. Verifique o desbloqueio com frase antes de excluir a chave antiga no gerenciador. Cadastre outra, se necessário. A desativação local não apaga a chave do dispositivo.

## Quando não funciona

- Se o navegador não oferecer WebAuthn, confira HTTPS, localhost, a porta, a confiança na CA e as opções de verificação no autenticador. Prefira um perfil dedicado onde outros sites locais não usem credenciais com o mesmo nome.
- Uma nova tentativa na mesma aba ou outra aba do mesmo navegador substitui o desafio anterior daquela finalidade. Cada desafio expira em 90 segundos. Após erro ou cancelamento, volte à tela e comece outra tentativa. Se o navegador criou uma credencial mas o servidor recusou a frase, ela pode ter ficado no dispositivo sem vínculo com o DayByDay. Verifique o estado do cadastro antes de apagá-la.
- Em caso de perda, recupere a partir do kit em uma instalação nova e encerre a antiga. A recuperação invalida o segundo fator anterior. Refaça o cadastro. Remover arquivos de configuração ou apagar o registro da chave no dispositivo não desativa o fator exigido pelo servidor.

## Contrato e proteção

O código usa [Fido2NetLib 4.3.3](https://www.nuget.org/packages/Fido2/4.3.3) com RP ID `localhost`, origem exata `https://localhost:7443`, attestation `none`, ES256 ou RS256 e `userVerification: required`. As cerimônias seguem [WebAuthn](https://www.w3.org/TR/webauthn-3/). A chave privada permanece no autenticador. Nenhuma biometria é recebida. O servidor verifica usuário opaco, origem, identificação do autenticador, desafio, assinatura e contador quando suportado. Um contador sempre zero não detecta clonagem.

| Rota | Acesso e finalidade |
|---|---|
| GET `/api/webauthn/status` | Sessão aberta. Informa se o fator está ativo |
| POST `/api/webauthn/options` | CSRF e origem válida. Informa se o fator é necessário e gera desafio para desbloqueio. Com `disable: true` exige também sessão aberta e gera um desafio exclusivo de remoção |
| POST `/api/webauthn/register-options` | Sessão aberta e CSRF. Gera opções de cadastro somente se não houver outro fator |
| POST `/api/webauthn/configure` | Sessão, CSRF, frase e prova de cadastro ou remoção. Confirma alteração por atualização condicional do envelope e bloqueia o cofre |
| POST `/api/session/unlock` | CSRF e frase. Com fator ativo exige `assertion` e persiste o contador antes de abrir a sessão |

Os desafios aleatórios de 32 bytes permanecem somente em memória. Cada finalidade tem uma tentativa pendente por cookie antiforgery. O cadastro e a remoção vinculam também o cookie de sessão. Os desafios são consumidos antes da verificação da resposta e perdem validade no reinício. O estado público de ativação é observável localmente. A resposta de desbloqueio não enumera IDs de chave. O identificador, usuário opaco, chave pública, elegibilidade para backup e contador são cifrados com a chave de máquina, dentro do envelope autenticado. Como o restante do banco local, esse estado depende de uma referência independente para detectar a substituição completa por uma versão antiga.

## Evidência

Execute `dotnet test tests/DayByDay.Tests -c Release --filter FullyQualifiedName~WebAuthnTests`. Os testes usam chaves ES256 sintéticas geradas em memória e o verificador real. Exercitam cadastro, assinatura, repetição, contador regressivo, ausência da verificação do usuário, troca de navegador, troca de finalidade, expiração, corrupção e origem incorreta. A compatibilidade com o seu hardware e com os gerenciadores do sistema requer ensaio presencial.
