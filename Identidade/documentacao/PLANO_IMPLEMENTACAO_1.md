# Plano de Implementação 1 — API de Identidade

> **Idioma e nomenclatura:** o idioma oficial é português brasileiro. Identificadores próprios, documentação, comentários, mensagens e exemplos devem ser escritos em português; nomes obrigatórios de APIs, bibliotecas, protocolos, padrões externos e ferramentas permanecem conforme exigidos tecnicamente.

## 1. Objetivo e modo de execução

Este plano organiza a implementação futura da API de Identidade em etapas pequenas, sequenciais e verificáveis. A arquitetura de referência é [ARQUITETURA.md](./ARQUITETURA.md), junto das convenções de `Identidade/.github/copilot-instructions.md` e `CONTEXTO_PROJETO.md`.

Este documento não cria a solução, projetos .NET, código ou infraestrutura. Cada etapa deverá ser executada e validada antes de iniciar a seguinte. Alterações arquiteturais não previstas exigem revisão e aprovação antes da implementação.

## 2. Pendências que devem ser fechadas durante o plano

As definições abaixo permanecem pendentes na documentação de arquitetura. Devem ser resolvidas e registradas antes da etapa que delas depende, sem assumir uma alternativa por antecipação:

- Retenção e proteção da carga caixa de saída com dados mínimos de perfil.
- Detalhes operacionais de concessão temporária: duração, renovação, controle de concorrência e proteção contra atualizações tardias; mecanismo de variação aleatória e tratamento de `Retry-After` dentro dos parâmetros aprovados.
- Algoritmo/configuração de assinatura e rotação de chaves JWT dos usuários finais; política de revogação da família de tokens de renovação em caso de reutilização.
- Política de senha e contratos finais dos pontos de acesso de cadastro, autenticação, renovação/revogação de tokens e consulta segura do cadastro.

Os valores já aprovados não são pendências: duas tentativas HTTP síncronas no total; intervalo inicial de 5 segundos; fator de crescimento 2; máximo de 15 minutos; variação aleatória habilitada; consulta da caixa de saída a cada 30 segundos; token de acesso de 15 minutos; token de renovação de 7 dias; três estados de cadastro; HTTP 201 para cadastro completo e HTTP 202 para cadastro incompleto, com estado explícito.

## 3. Etapas de implementação

### Etapa 1 — Estrutura da solução e dos projetos

**Objetivo:** preparar o esqueleto da Identidade sem implementar funcionalidades de negócio.

**Atividades:**
- Criar `Identidade.sln` e os projetos `Identidade.API`, `Identidade.Aplicacao`, `Identidade.Dominio` e `Identidade.Infraestrutura`.
- Criar os projetos de teste separados para Domínio, Aplicação, Infraestrutura e API.
- Configurar referências conforme a direção de dependências da arquitetura. A API referencia Infraestrutura somente para composição da injeção de dependência.
- Definir configurações iniciais e manter segredos fora do repositório.

**Arquivos/projetos envolvidos:** `Identidade.sln`; `codigo-fonte/Identidade.API/`; `codigo-fonte/Identidade.Aplicacao/`; `codigo-fonte/Identidade.Dominio/`; `codigo-fonte/Identidade.Infraestrutura/`; `testes/Identidade.Dominio.Testes/`; `testes/Identidade.Aplicacao.Testes/`; `testes/Identidade.Infraestrutura.Testes/`; `testes/Identidade.API.Testes/`.

**Conclusão:** solução e projetos compilam; referências não violam arquitetura limpa; nenhum projeto contém regras de outra camada.

**Validação/testes:** restaurar e compilar a solução; executar os projetos de teste vazios ou de verificação de estrutura; revisar referências entre projetos.

### Etapa 2 — Modelo de domínio da identidade

**Objetivo:** definir os conceitos e regras independentes de HTTP e persistência.

**Atividades:**
- Modelar identidade, credenciais e estados `Pendente`, `Ativo` e `RevisãoNecessária`.
- Definir transições permitidas, incluindo a regra de que somente `Ativo` pode autenticar.
- Definir invariantes de identidade e credenciais sem introduzir decisões ainda pendentes.

**Arquivos/projetos envolvidos:** `codigo-fonte/Identidade.Dominio/`; `testes/Identidade.Dominio.Testes/`.

**Conclusão:** regras centrais estão expressas no Domínio e não dependem de API, Aplicação, Infraestrutura ou bibliotecas de persistência.

**Validação/testes:** testes unitários para estados, transições inválidas e bloqueio de autenticação fora do estado `Ativo`; compilar Domínio e seus testes.

### Etapa 3 — Contratos e casos de uso da Aplicação

**Objetivo:** definir os contratos de aplicação e a orquestração sem acessar banco ou HTTP diretamente.

**Atividades:**
- Definir o padrão de resultados com `Sucesso`, `Valor` e `Erros`.
- Definir objetos de transferência de dados e casos de uso para cadastro, autenticação, consulta do estado e gerenciamento futuro de tokens.
- Definir interfaces de Repositório e a interface da integração HTTP com a API de Usuários.
- Definir os resultados de cadastro que distinguem `Ativo`, `Pendente` e `RevisãoNecessária` e suportam o mapeamento HTTP aprovado.
- Definir contratos para processar caixa de saída; a Aplicação será responsável pela coordenação.

**Arquivos/projetos envolvidos:** `codigo-fonte/Identidade.Aplicacao/`; `codigo-fonte/Identidade.Dominio/`; `testes/Identidade.Aplicacao.Testes/`.

**Conclusão:** Aplicação depende somente de Domínio e de suas próprias abstrações; controladores e infraestrutura não são necessários para testar casos de uso.

**Validação/testes:** testes unitários com implementações substitutas das interfaces para resultados de sucesso, falhas esperadas e exceções; verificar padrão de resultados consistente.

### Etapa 4 — Persistência inicial e infraestrutura de dados

**Objetivo:** implementar o acesso exclusivo da Identidade ao seu banco de dados.

**Atividades:**
- Instalado o provedor Oracle `MySql.EntityFrameworkCore` 10.0.12 e `Microsoft.EntityFrameworkCore.Design` 10.0.12; usada a ferramenta `dotnet-ef` 10.0.12 para desenvolvimento de migrações.
- Implementados na Infraestrutura o contexto, mapeamentos e Repositórios das entidades de domínio, registros idempotentes e eventos pendentes.
- O identificador de acesso é normalizado para maiúsculas invariantes e sua unicidade é garantida por collation MySQL sem distinção de maiúsculas/minúsculas.
- Criada e validada a migration inicial da Identidade; chaves idempotentes têm escopo global e validade de 24 horas desde a criação. O histórico não é removido automaticamente, e reservas expiradas continuam protegidas enquanto a identidade estiver `Pendente`.
- A conexão está externalizada: `appsettings.json` contém apenas servidor, porta e banco; o valor completo/credenciais são fornecidos pelo ambiente.
- Implementados testes de integração com MySQL 8.4 via `Testcontainers.MySql` 4.17.0.
- Não acessar nem compartilhar tabelas da API de Usuários.

**Arquivos/projetos envolvidos:** `codigo-fonte/Identidade.Infraestrutura/`; interfaces em `codigo-fonte/Identidade.Aplicacao/`; `testes/Identidade.Infraestrutura.Testes/`.

**Conclusão:** o provedor oficial Oracle (`MySql.EntityFrameworkCore`) está configurado na versão 10.0.12, compatível com EF Core 10 e MySQL Server 8.0 ou posterior; operações de persistência passam exclusivamente pelos Repositórios da Infraestrutura; migrações representam o esquema próprio da Identidade; a conexão não contém credenciais no código.

**Validação/testes:** restaurar os pacotes estáveis nas versões fixadas; compilar e executar todos os testes; executar testes de integração com MySQL via Testcontainers; gerar e validar a migration; verificar concorrência, atomicidade, unicidade e ausência de acesso ao banco da API de Usuários.

### Etapa 5 — API mínima e composição de dependências

**Objetivo:** estabelecer a hospedagem HTTP e verificar a composição das camadas antes dos fluxos funcionais.

**Atividades:**
- Configurar inicialização da API, injeção de dependência e tratamento de respostas.
- Referenciar Infraestrutura somente no ponto de composição das dependências.
- Configurar OpenAPI/Swagger e estrutura inicial de controladores, sem regras de negócio nelas.
- Definir e validar as configurações externas necessárias ao ambiente de hospedagem.

**Arquivos/projetos envolvidos:** `codigo-fonte/Identidade.API/`; registro de dependências em `codigo-fonte/Identidade.Infraestrutura/`; `testes/Identidade.API.Testes/`.

**Conclusão:** API inicia com dependências compostas; Controladores delegam à Aplicação e apenas convertem resultados em HTTP.

**Validação/testes:** teste de inicialização/integração da API, verificação da documentação OpenAPI e teste de conversão de padrão de resultados sem acesso direto a Repositório.

### Etapa 6 — Idempotência e persistência inicial do cadastro

**Objetivo:** garantir que o cadastro recebido pela Identidade seja persistente e seguro contra repetição e concorrência.

**Atividades:**
- Persistir a chave global de idempotência e sua associação à solicitação, aplicando validade de 24 horas desde a criação; manter o histórico e a reserva enquanto o cadastro estiver `Pendente`.
- Calcular a impressão digital com HMAC-SHA-256, representação canônica versionada e chave externa, sem persistir a senha nem expô-la em logs.
- Persistir a identidade inicialmente como `Pendente`.
- Tratar repetição da mesma chave/conteúdo como a mesma operação e rejeitar reutilização da chave com conteúdo divergente.
- Implementar a persistência do segredo de consulta aleatório separado da chave de idempotência, com proteção aprovada.

**Arquivos/projetos envolvidos:** `codigo-fonte/Identidade.Aplicacao/`; `codigo-fonte/Identidade.Dominio/`; `codigo-fonte/Identidade.Infraestrutura/`; `codigo-fonte/Identidade.API/`; testes de Aplicação, Infraestrutura e API.

**Conclusão:** submissões repetidas não criam identidades duplicadas; cadastro não concluído não permite autenticação; segredo de consulta não é armazenado ou registrado em texto puro.

**Validação/testes:** testes concorrentes de idempotência, mesma chave com conteúdo diferente, repetição após resposta perdida, armazenamento protegido do segredo e mapeamento de erros.

**Estado da execução (22/12/2026):** implementados os provedores reais de hash de credenciais, impressão digital HMAC e proteção do segredo; adicionada a persistência EF Core do key ring em `DataProtectionKeys` e sua migration. Os testes com MySQL via Testcontainers validam persistência atômica, repetição idempotente após recriar o provedor, conflitos, hash de senha e recuperação do segredo. A remoção da cópia protegida 24 horas após o estado terminal será acionada junto ao processamento periódico da Etapa 8; o segredo permanece enquanto `Pendente`, e o histórico e o verificador permanecem.

### Etapa 7 — Integração HTTP com API de Usuários

**Objetivo:** criar perfil por integração HTTP, sem dependência de banco compartilhado.

**Atividades:**
- Fechar o contrato HTTP com a API de Usuários, autenticação entre serviços e classificação de respostas.
- Implementar a interface já definida na Aplicação por meio de cliente HTTP na Infraestrutura.
- Configurar ponto de acesso, tempo limite, cancelamento e autenticação externamente.
- Garantir que a Aplicação coordene a operação e classifique falhas; impedir retentativas ocultas no cliente HTTP.

**Arquivos/projetos envolvidos:** `codigo-fonte/Identidade.Aplicacao/`; `codigo-fonte/Identidade.Infraestrutura/`; configuração de injeção de dependência em `codigo-fonte/Identidade.API/`; testes de Aplicação, Infraestrutura e integração HTTP.

**Conclusão:** a chamada funciona pelo contrato aprovado; nenhuma camada acessa diretamente o banco do outro serviço; respostas transitórias, permanentes e idempotentes são distinguidas.

**Validação/testes:** testes com cliente HTTP substituto para sucesso, duplicidade idempotente, conflito, tempo limite, cancelamento, `429` e `5xx`; testes do contrato quando ambiente da API de Usuários estiver disponível.

**Estado da execução (22/12/2026):** implementados o cliente HTTP sem retentativas próprias, o POST `/api/v1/usuarios` com `IdentidadeId` e `Idempotency-Key`, classificação de respostas, propagação de `Retry-After`, token de serviço RS256 e endpoint JWKS com rotação por `kid`. Testes simulados validam assinatura/claims, corpo sem segredos, respostas, timeout, conexão e JWKS. A regressão completa passou com 59 testes e o build não apresentou warnings ou erros; a auditoria NuGet não encontrou pacotes vulneráveis. A API de Usuários não existe no workspace; por isso a validação ponta a ponta do contrato e a validação do consumidor JWKS permanecem pendentes e não são declaradas concluídas.

### Etapa 8 — Caixa de saída transacional e recuperação

**Objetivo:** garantir que identidade e operação de criação de perfil sejam persistidas juntas e recuperadas após falhas.

**Atividades:**
- Persistir identidade `Pendente`, registro de idempotência e mensagem caixa de saída na mesma transação local.
- Implementar Repositórios e operações atômicas de persistência e concessão temporária na Infraestrutura.
- Implementar na Aplicação a coordenação do processamento síncrono e periódico da caixa de saída.
- Remover a cópia protegida do segredo de consulta 24 horas após o cadastro alcançar estado terminal; mantê-la enquanto `Pendente` e preservar o verificador e o histórico.
- Implementar na API um `BackgroundService` que invoque o caso de uso da Aplicação a cada 30 segundos; não colocar regras de processamento no processo de recuperação.
- Implementar duas tentativas HTTP síncronas no total e as configurações aprovadas: 5 segundos de intervalo inicial, fator 2, máximo 15 minutos e variação aleatória habilitada.
- Configurar concessão temporária persistente, expiração/retomada e proteção contra concorrência entre requisição síncrona e múltiplas instâncias do processo de recuperação.
- Em sucesso, concluir caixa de saída e ativar identidade na mesma transação local; em falha transitória, manter `Pendente`; em falha permanente, definir `RevisãoNecessária`.

**Arquivos/projetos envolvidos:** `codigo-fonte/Identidade.Aplicacao/`; `codigo-fonte/Identidade.Infraestrutura/`; `codigo-fonte/Identidade.API/`; migrações e testes de Aplicação, Infraestrutura e API.

**Conclusão:** identidade e caixa de saída são atômicas; reinício não perde operações; concessões temporárias impedem processamento concorrente indevido; repetição não duplica perfis; estados e respostas respeitam a arquitetura.

**Validação/testes:** simular falha da API de Usuários, tempo limite após criação remota, queda da Identidade durante processamento, expiração de concessão temporária, execução em múltiplas instâncias e espera progressiva/variação aleatória com relógio e aleatoriedade controláveis.

**Estado da execução (22/12/2026):** implementados processamento síncrono limitado a duas tentativas, worker com intervalo configurável de 30 segundos, leases de 45 segundos renovados a cada 15, reivindicação/atualização condicionadas ao token de lease, backoff exponencial com full jitter, limite de 15 minutos e propagação limitada de `Retry-After`. Conclusão e encaminhamento para revisão atualizam identidade e evento na mesma transação; falhas HTTP ocorrem fora dela. O worker limpa a cópia protegida do segredo 24 horas após estado terminal. Testes MySQL validam processamento, expiração/renovação do lease, concorrência, atualização tardia, retenção e recuperação após recriação do provedor.

### Etapa 9 — Consulta segura do cadastro e respostas HTTP

**Objetivo:** permitir que o cliente consulte o resultado de cadastro não concluído com segurança.

**Atividades:**
- Implementar ponto de acesso de consulta autenticado pelo segredo aleatório separado da chave de idempotência.
- Aplicar limitação de requisições e retornar apenas estado e dados operacionais não sensíveis.
- Retornar HTTP 201 para cadastro completamente concluído e HTTP 202 para cadastro aceito ainda incompleto, incluindo explicitamente `Pendente` ou `RevisãoNecessária`.
- Documentar ponto de acesso, autenticação, respostas e erros no OpenAPI.

**Arquivos/projetos envolvidos:** `codigo-fonte/Identidade.API/`; `codigo-fonte/Identidade.Aplicacao/`; `codigo-fonte/Identidade.Infraestrutura/`; `testes/Identidade.API.Testes/`.

**Conclusão:** somente portador do segredo válido consulta o cadastro; respostas não expõem dados de perfil nem detalhes técnicos; códigos e estados correspondem à Aplicação.

**Validação/testes:** testes para segredo válido/inválido, repetição idempotente, limitação de requisições, estados e respostas `201`/`202`; revisar exemplos OpenAPI para garantir ausência de segredos reais.

**Estado da execução (22/12/2026):** implementados `POST /api/v1/cadastros` e `GET /api/v1/cadastros/{identificadorIdentidade}/status`; o segredo de consulta usa o header `X-Segredo-Consulta`, respostas não distinguem cadastro inexistente de segredo inválido e o limite inicial é 10 consultas por minuto por endereço remoto/instância. Testes de API verificam `201`, `202`, `404`, body, header e `429`; testes de Aplicação cobrem verificação e mensagens indistinguíveis.

### Etapa 10 — Autenticação e token de acesso JWT

**Objetivo:** autenticar somente identidades ativas e emitir token de acesso JWT conforme a decisão aprovada.

**Atividades:**
- Fechar as pendências de política de senha, algoritmo/configuração de assinatura e rotação de chaves.
- Implementar validação de credenciais e derivação segura de hash de senha, sem algoritmos criptográficos próprios.
- Impedir autenticação de identidades `Pendente` ou `RevisãoNecessária`.
- Emitir token de acesso JWT com validade inicial de 15 minutos, declarações mínimas e validação consistente.
- Externalizar chaves e configurações; não registrar credenciais ou tokens.

**Arquivos/projetos envolvidos:** `codigo-fonte/Identidade.Dominio/`; `codigo-fonte/Identidade.Aplicacao/`; `codigo-fonte/Identidade.Infraestrutura/`; `codigo-fonte/Identidade.API/`; testes unitários e de integração.

**Conclusão:** só identidade `Ativo` recebe token de acesso válido; tokens expirados ou inválidos são rejeitados; nenhum segredo aparece em resposta indevida ou log.

**Validação/testes:** testes de credenciais válidas/inválidas, estados de cadastro, assinatura, declarações mínimas, expiração e validação de JWT; revisar logs e respostas de falha.

**Estado da execução (22/12/2026):** implementados o endpoint de autenticação, política inicial de senha (12–128 caracteres), hash PasswordHasher, emissão RS256, validação JwtBearer de assinatura/issuer/audience/expiração/kid, claims mínimos e JWKS com coexistência de chaves. Testes de aplicação e API cobrem credenciais e estados genéricos, token válido e tokens com emissor, audiência, assinatura ou validade incorretos. Integração MySQL confirma login e validação da assinatura real.

### Etapa 11 — Tokens de renovação, rotação e revogação

**Objetivo:** implementar renovação de sessão segura conforme as decisões aprovadas.

**Atividades:**
- Persistir tokens de renovação por hash, com validade inicial de 7 dias.
- Implementar rotação em uso válido e revogação.
- Fechar e implementar a política aprovada de detecção de reutilização e revogação da família de tokens.
- Garantir que a renovação não contorne o estado da identidade: somente `Ativo` pode receber tokens.

**Arquivos/projetos envolvidos:** `codigo-fonte/Identidade.Dominio/`; `codigo-fonte/Identidade.Aplicacao/`; `codigo-fonte/Identidade.Infraestrutura/`; `codigo-fonte/Identidade.API/`; testes unitários e de integração.

**Conclusão:** token em claro não é persistido; token rotacionado não pode ser reutilizado com sucesso; expiração e revogação são aplicadas.

**Validação/testes:** testes para renovação, expiração, rotação, revogação, reutilização, concorrência na rotação e identidade não ativa.

**Estado da execução (22/12/2026):** implementados refresh tokens aleatórios de 256 bits, persistência somente do hash, validade de sete dias, rotação transacional, revogação e revogação da família diante de reutilização, incluindo duas instâncias concorrentes. Testes MySQL validam hash não reversível, rotação concorrente e revogação de toda a família; teste integrado autentica, valida JWT, renova e confirma a revogação após replay.

### Etapa 12 — Endurecimento e testes integrados do fluxo

**Objetivo:** validar o fluxo completo de cadastro até autenticação com falhas distribuídas.

**Atividades:**
- Executar testes de integração cobrindo Identidade, persistência e contrato HTTP com a API de Usuários.
- Revisar consistência de padrão de resultados, status HTTP, OpenAPI, logs em português e formato `[NomeArquivo.NomeMetodo]`.
- Verificar configuração externa, mensagens seguras, limites de tentativas e recuperação operacional.
- Corrigir apenas problemas relacionados ao fluxo aprovado antes de avançar para empacotamento.

**Arquivos/projetos envolvidos:** todos os projetos `codigo-fonte/` e `testes/`; `Identidade/documentacao/` para documentação operacional/API estritamente relacionada.

**Conclusão:** fluxo completo e seus cenários críticos passam pelos testes; falhas esperadas não expõem dados sensíveis; pendências restantes estão documentadas.

**Validação/testes:** executar testes unitários, de integração e de contrato; validar casos de concorrência, indisponibilidade, recuperação após reinício e transições de estado.

**Estado da execução (22/12/2026):** adicionados testes integrados com MySQL Testcontainers para cadastro idempotente, proteção Data Protection, lease/Outbox, consulta do segredo, autenticação real, validação RS256, persistência de refresh hashes, rotação concorrente e revogação de família. Testes HTTP simulados cobrem o contrato com Usuários, JWT de serviço e JWKS. A API de Usuários não está no workspace; a validação remota ponta a ponta continua como limitação externa.

**Validação final:** restore concluído; build Release com 0 warnings/0 errors; 81 testes aprovados (11 Domínio, 32 Aplicação, 14 API, 24 Infraestrutura), 0 falhas; auditoria NuGet sem vulnerabilidades; model snapshot EF sem alterações pendentes. As quatro migrations foram aplicadas com sucesso em MySQL 8.4 no Compose de teste. A verificação de migrations contra um banco não provisionado no host não pôde determinar o estado atual desse host; esse comportamento não invalida a aplicação das migrations observada no container efêmero.

### Etapa 13 — Docker

**Objetivo:** empacotar a API após validar seu funcionamento fora do contêiner.

**Atividades:**
- Criar Dockerfile da API de Identidade e configurar execução sem segredos embutidos.
- Externalizar configuração necessária para execução local/contêiner.
- Criar Docker Compose exclusivamente como ambiente local da Identidade, com banco separado e volume persistente; não implantar outros microsserviços nesse arquivo.

**Arquivos/projetos envolvidos:** `Identidade/Dockerfile`; configurações de execução da Identidade; documentação local em `Identidade/documentacao/` se necessário.

**Conclusão:** imagem é reproduzível, inicia com configuração externa e não inclui credenciais ou arquivos locais sensíveis.

**Validação/testes:** construir a imagem; iniciar a API em ambiente controlado; verificar saúde/inicialização, conectividade configurada e ausência de segredos na imagem/logs.

**Estado da execução (22/12/2026):** imagem final construída com build multi-stage. Compose validado com MySQL 8.4, volume isolado, secrets temporários fora da imagem, migrations EF aplicadas explicitamente e endpoints `/health/live`, `/health/ready` e JWKS respondendo `200`. Os containers e o volume de teste foram removidos ao final; nenhuma credencial de teste foi persistida.

### Etapa 14 — Kubernetes

**Objetivo:** preparar implantação Kubernetes depois do empacotamento Docker validado.

**Atividades:**
- Criar manifestos próprios da API de Identidade para implantação, configuração externa, verificações de integridade e recursos operacionais necessários.
- Garantir que múltiplas réplicas possam executar o `BackgroundService` com segurança por meio das concessões temporárias persistentes e idempotência.
- Manter segredos em mecanismos de configuração próprios do ambiente, sem embuti-los nos manifestos versionados.

**Arquivos/projetos envolvidos:** `Identidade/manifestos/`; documentação de implantação em `Identidade/documentacao/` quando necessária.

**Conclusão:** implantação respeita isolamento de dados, configuração externa, recuperação distribuída e concorrência entre réplicas.

**Validação/testes:** validar manifestos, implantar em ambiente de teste e verificar inicialização, saúde, processamento de caixa de saída por múltiplas réplicas e comportamento após reinício.

**Estado da execução (22/12/2026):** Deployment de duas réplicas, Service, ConfigMap, referência a Secrets externos, probes, limites e rolling update adicionados. Manifestos aplicados e validados em cluster kind temporário: duas réplicas prontas, Service com endpoints, `/health/live` e JWKS retornaram `200`, e `rollout restart` concluiu com duas réplicas. O cluster preexistente `kind-istio-lab` não foi alterado. O MySQL de Kubernetes permanece externo e não foi provisionado no cluster temporário; disponibilidade de serviço remoto de Usuários também não foi exercitada.

### Correções pós-auditoria final

- Os limites por IP usam janela fixa compartilhada no MySQL; se a quota não puder ser consultada, a API falha fechada com `503`. A política só confia em `X-Forwarded-For` vindo de IP/CIDR configurado em `Proxies__EnderecosConfiaveis`.
- Readiness verifica conexão e migrations pendentes sem aplicar migrations; liveness não depende do banco.
- A finalização da Outbox confere o lease atual dentro da transação que atualiza evento e identidade.
- Registros idempotentes persistem `VersaoChaveImpressao`; repetições recalculam HMAC usando a versão armazenada, permitindo manter a chave antiga até cadastros pendentes e registros ainda válidos não dependerem dela. A migration `VersaoChaveImpressao` atribui `v1` a registros legados.
- Login atualiza hashes antigos após verificar a senha, com gravação condicional ao hash anterior.
- Hosts externos devem ser enumerados em `AllowedHosts`; o Compose aceita `IDENTIDADE_ALLOWED_HOSTS`. HTTP para Usuários só é permitido em Development com opt-in local explícito.
- Data Protection usa diretamente o `ContextoIdentidade` somente para a tabela oficial do key ring, exceção técnica documentada à regra de Repositórios para acesso ao banco.
- Validação final das correções: restore concluído; build Release sem warnings/erros; 111 testes aprovados (11 Domínio, 34 Aplicação, 20 API, 46 Infraestrutura), incluindo cenários concorrentes com MySQL via Testcontainers. A integração HTTP real com Usuários continua não exercitada por indisponibilidade desse serviço no workspace; os testes com handlers substitutos não foram considerados validação ponta a ponta.

## 4. Critério de avanço entre etapas

Uma etapa só é considerada concluída quando seus critérios de conclusão e validações forem atendidos, seus testes relevantes estiverem aprovados e a documentação relacionada estiver atualizada. Se uma pendência exigir decisão arquitetural, interromper apenas a etapa dependente, registrar o motivo e solicitar aprovação antes de escolher uma alternativa.
