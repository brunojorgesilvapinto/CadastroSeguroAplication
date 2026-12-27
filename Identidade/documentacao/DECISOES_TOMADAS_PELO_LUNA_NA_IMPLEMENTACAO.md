# Decisões tomadas pelo Luna na implementação

Registro de decisões técnicas adotadas durante a implementação das Etapas 6 a 14. Os valores externos continuam configuráveis e nenhum segredo real deve ser registrado neste documento.

## Etapa 6 — Cadastro e idempotência

- Hash de senha com `PasswordHasher` do ASP.NET Core Identity.
- Impressão digital HMAC-SHA-256 sobre JSON canônico versionado (`Versao=1`), contendo identificador de acesso normalizado e senha. A chave de idempotência é excluída da impressão digital e usada para localizar a operação. Chave HMAC Base64 externa com pelo menos 256 bits.
- Segredo de consulta aleatório de 256 bits; verificador SHA-256 comparado em tempo constante.
- Proteção da cópia recuperável com ASP.NET Core Data Protection e propósito `Identidade.SegredoConsulta.v1`; `Application Name` fixo `Identidade`.
- Key ring local persistido fora do repositório em `LocalApplicationData/AplicacaoCadastro/Identidade/ChavesProtecao`; em implantação, tabela MySQL `DataProtectionKeys` via EF Core. Certificado PFX atual e certificados anteriores são fornecidos externamente.
- Manter a cópia criptografada do segredo enquanto o cadastro estiver `Pendente`; removê-la 24 horas após estado terminal, mantendo o verificador e o histórico.

## Etapa 7 — Integração HTTP e identidade de serviço

- Cliente envia `POST /api/v1/usuarios`, body com apenas `IdentidadeId` e header `Idempotency-Key` com o identificador estável da operação Outbox.
- Timeout por chamada de 10 segundos, configurável externamente; cliente sem retentativas automáticas.
- HTTPS é obrigatório fora de `Development`; HTTP só pode ser habilitado explicitamente para endereços loopback em Development, impedindo que uma variável de ambiente isolada transforme um destino remoto HTTP em destino autorizado.
- `200`/`201` são sucesso; `400` é validação; `409` é conflito; `408`, `429`, `5xx`, timeout e falha de conexão são transitórios; outras respostas `4xx` são permanentes.
- `Retry-After` é propagado como instante sugerido para nova tentativa; a Etapa 8 limita a espera operacional a 15 minutos.
- Token de serviço RS256 com `sub` igual ao identificador do cliente, escopo único `perfis:criar`, emissor e audiência externos, duração padrão máxima de 300 segundos e `kid` obrigatório.
- JWKS público em `/.well-known/jwks.json`, cache `public, max-age=60`; publicar a chave ativa e todas as chaves públicas anteriores configuradas. O consumidor deve atualizar o JWKS uma vez quando receber `kid` desconhecido.
- Não exigir chave JWT de serviço na inicialização; carregar a chave privada somente quando emitir token e as chaves públicas quando atender JWKS.

## Etapa 8 — Caixa de saída

- Lease de 45 segundos, renovado a cada 15 segundos enquanto o processamento estiver ativo. Toda renovação e atualização final exige correspondência do identificador de concessão atual.
- Um worker processa sequencialmente até 20 eventos elegíveis por ciclo; múltiplas instâncias são coordenadas pelos leases persistidos.
- Full jitter uniforme entre zero e o atraso exponencial calculado; atraso máximo de 15 minutos.
- Um `Retry-After` maior que 15 minutos é limitado a 15 minutos. Para uma resposta síncrona, a segunda tentativa só é aguardada dentro da requisição quando o atraso calculado não exceder o intervalo inicial de 5 segundos; caso contrário, o cadastro permanece pendente para recuperação em segundo plano.
- Chamadas HTTP ficam fora das transações; aquisição do lease e aplicação do resultado são operações locais curtas e condicionadas ao identificador de concessão.

## Etapa 9 — API de cadastro e consulta

- Cadastro por `POST /api/v1/cadastros`, chave idempotente em `Idempotency-Key`.
- Consulta por `GET /api/v1/cadastros/{identificadorIdentidade}/status`; segredo enviado no header `X-Segredo-Consulta`, evitando segredo em URL e logs de caminho.
- Cadastro `Ativo` retorna `201`; `Pendente` e `RevisaoNecessaria` retornam `202`. Identificador ausente e segredo inválido compartilham resposta `404` genérica.
- Rate limit inicial: janela fixa de 10 consultas por minuto por endereço remoto, com contadores MySQL compartilhados entre as instâncias.
- A cópia protegida do segredo é removida após 24 horas em estado terminal; o verificador permanece e continua permitindo consulta segura conforme a política definida.

## Etapas 10–11 — Autenticação e tokens de sessão

- Política inicial de senha: 12 a 128 caracteres; não impor regras de composição por classe de caracteres. A senha é armazenada somente por `PasswordHasher` do ASP.NET Core Identity.
- Token de acesso JWT assinado RS256, validade configurável de até 15 minutos, `iss=Identidade`, `aud=AplicacaoCadastro`, `sub` com GUID estável da identidade, `jti`, `iat`, `kid` obrigatório e sem claims de perfil adicionais.
- A chave privada PEM e o `kid` ativo usam `Autenticacao__TokenAcesso__ChavePrivada__CaminhoArquivo` e `...__Kid`; as chaves públicas anteriores usam pares `Autenticacao__TokenAcesso__ChavesPublicasAnteriores__{índice}__Kid` e `...__CaminhoArquivo`. Todas permanecem fora do repositório. O endpoint JWKS agrega as chaves de serviço para Usuários e as chaves de tokens de acesso.
- JwtBearer valida assinatura RS256, emissor, audiência, expiração e `kid`; tolerância de relógio de 60 segundos. Chaves desconhecidas ou tokens sem `kid` válido são rejeitados.
- Refresh token tem 256 bits aleatórios, é entregue em hexadecimal e somente o resumo SHA-256 é persistido. Validade inicial de sete dias.
- Rotação, criação do token substituto e marcação do token anterior ocorrem em uma transação local. Reutilização de um refresh token já substituído revoga todos os tokens da família. Revogação explícita também revoga a família toda.
- Limite inicial: 5 tentativas de login por minuto por endereço remoto e 10 operações de refresh/revogação por minuto, compartilhados entre instâncias via MySQL.

## Etapas 12–14 — Endurecimento, Docker e Kubernetes

- Testes entre microsserviços usam `HttpMessageHandler` de teste; a API de Usuários não existe no workspace e nenhum stub de produção foi criado.
- Health endpoints respondem com o estado do processo e não se conectam ao banco durante startup/readiness. Conectividade de dependências deve ser validada separadamente.
- Compose local contém MySQL 8.4 persistente, com credenciais obrigatórias externas; Kubernetes implanta apenas a API em duas réplicas e usa MySQL externo.
- Docker usa build multi-stage, runtime .NET 10, usuário não privilegiado, healthcheck HTTP e não copia PEM/PFX/segredos.
- Objetos Secret preenchidos não são incluídos. Nomes de Secrets, chaves exigidas e provisionamento estão documentados em `OPERACAO_CONTAINER_KUBERNETES.md`.
- Imagem Docker construída e executada via Compose; MySQL 8.4 ficou saudável, as migrations foram aplicadas explicitamente e health/readiness/JWKS responderam `200`. O volume e os arquivos de teste foram removidos após a validação.
- Imagem final carregada num cluster kind temporário dedicado; Deployment de duas réplicas, endpoints do Service, health/JWKS e `rollout restart` passaram. O cluster `kind-istio-lab` existente não foi alterado; o cluster temporário foi removido.
- Pacotes adicionais: `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` 10.0.16 para key ring compartilhado via EF Core; `Microsoft.Extensions.Identity.Core` 10.0.16 para `PasswordHasher`; `Microsoft.IdentityModel.Tokens.Jwt` 8.25.0 para emissão RS256; `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.16 para validação JWT; `Microsoft.Extensions.Http` 10.0.16 para o cliente tipado; `Microsoft.Bcl.Cryptography` 10.0.16 para substituir versão transitiva vulnerável. A auditoria NuGet final não encontrou vulnerabilidades.
- Validação final em Release: build sem warnings/erros e 81 testes aprovados (11 Domínio, 32 Aplicação, 14 API, 24 Infraestrutura); sem falhas.

## Correções posteriores à auditoria final

- O limitador passou a usar janelas fixas persistidas em `ContadoresLimiteRequisicoes` no MySQL compartilhado. A contagem local só agenda limpeza; indisponibilidade de banco falha fechada com `503`. Teste concorrente com Testcontainers MySQL verifica que, entre dez requisições concorrentes com limite cinco, exatamente cinco são aceitas e o contador permanece correto.
- `X-Forwarded-For` só é considerado se o peer estiver cadastrado em `Proxies__EnderecosConfiaveis` como IP/CIDR. Headers forjados por origem não confiável são ignorados; o teste de proxy confiável usa pares simétricos `X-Forwarded-For`/`X-Forwarded-Proto`.
- A Outbox só finaliza o evento se o token de lease ainda for o vigente e a alteração acontece na mesma transação das atualizações da identidade. Há teste concorrente de finalização no MySQL.
- A versão da chave HMAC é persistida junto ao registro idempotente. Repetições usam a versão do registro; a chave legada `ChaveBase64` continua disponível como versão `v1` mesmo quando a ativa muda para `v2`. As chaves anteriores precisam permanecer configuradas enquanto houver registros idempotentes válidos ou cadastros pendentes dependentes delas; há teste de recuperação de impressão `v1` após ativar `v2`.
- Readiness consulta conectividade e migrations pendentes por contrato de Repositório; liveness continua independente do banco. A verificação não executa migrations.
- O cliente HTTP de Usuários aceita HTTPS; HTTP exige Development, opt-in explícito e destino loopback. `AllowedHosts` não usa wildcard fora de Development e o Compose permite fornecer uma lista específica via `IDENTIDADE_ALLOWED_HOSTS`.
- Senhas verificadas com sucesso são rehashadas quando o `PasswordHasher` sinaliza necessidade. A gravação condicional pelo hash anterior impede atualizar registro que mudou desde a leitura.
- Exceção arquitetural explicitada: o provedor oficial Data Protection persiste o key ring com o `ContextoIdentidade` diretamente, como exigido pela biblioteca. Isso não libera acesso direto a dados de negócio fora dos Repositórios.
- A prontidão ponta a ponta com a API real de Usuários continua não validada; testes com handler substituto não são evidência de integração remota.
- Validação das correções em Release: restore concluído, build sem warnings/erros e 111 testes aprovados (11 Domínio, 34 Aplicação, 20 API, 46 Infraestrutura), incluindo Testcontainers MySQL para limite distribuído, atualização condicional de hash, migration de HMAC legada e concorrência da Outbox.

## Limitações externas conhecidas

- A API de Usuários ainda não existe no workspace. O contrato HTTP, o formato de autenticação e a publicação JWKS da Identidade são testados localmente com handlers e chaves de teste; conformidade ponta a ponta depende da API consumidora.
- Chaves HMAC, PFX de Data Protection, chave privada JWT, endereço da API de Usuários, emissor, audiência e identificador do cliente são fornecidos pelo ambiente. Valores reais não são armazenados no repositório nem neste documento.
- A integração remota com Usuários, o acesso a MySQL a partir de Kubernetes, o provisionamento real do gerenciador de Secrets e a validação de rotação com chaves operacionais permanecem dependentes da infraestrutura externa.
