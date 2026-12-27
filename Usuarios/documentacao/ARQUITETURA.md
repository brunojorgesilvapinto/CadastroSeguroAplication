# Arquitetura da API de Usuários

> **Idioma e nomenclatura:** o idioma oficial do projeto é português brasileiro. Identificadores próprios, documentação, comentários, logs, mensagens e exemplos devem ser escritos em português; nomes obrigatórios de APIs, bibliotecas, protocolos, padrões externos e ferramentas permanecem conforme exigidos tecnicamente.
>
> **Estado deste documento:** decisões P1–P9 estão resolvidas e registradas em [DECISOES_TOMADAS_IMPLEMENTACAO_1.md](./DECISOES_TOMADAS_IMPLEMENTACAO_1.md). A primeira versão é somente criação de perfil; itens futuros fora do escopo continuam sem aprovação e não devem ser implementados.

## 1. Objetivo e escopo

Este documento define a arquitetura técnica e funcional proposta para a API de Usuários e é referência para um futuro plano de implementação. A API mantém dados cadastrais e perfis; não cadastra identidades, autentica credenciais nem emite tokens.

O escopo inicial é a criação idempotente de perfil chamada pela API de Identidade por `POST /api/v1/usuarios`. O contrato descrito na arquitetura da Identidade é a referência para essa integração. Consulta e atualização de perfil ficam fora do escopo inicial e não devem ser expostas antes da definição dos campos e da autenticação/autorização de usuários finais.

Esta arquitetura não cria projetos, código, migrations, imagens, containers ou manifestos. Não define atributos pessoais não acordados.

## 2. Responsabilidades e limites dos serviços

O sistema possui três aplicações independentes:

| Aplicação | Responsabilidade |
|---|---|
| Intermediário | Receber tráfego externo e encaminhá-lo às APIs internas por meio de ASP.NET Core e YARP. |
| Identidade | Cadastrar identidades, gerenciar credenciais, autenticar e emitir/renovar tokens. Orquestra por HTTP a criação do perfil. |
| Usuários | Ser a autoridade de leitura e escrita dos perfis e dos dados cadastrais aprovados. |

Cada aplicação tem solução, ciclo de desenvolvimento, testes, implantação e propriedade de dados próprios. As aplicações podem usar a mesma instância física MySQL, mas cada uma usa banco lógico independente. Não compartilham tabelas, contexto EF Core, migrations ou consultas. Nenhum serviço, inclusive o Intermediário, consulta diretamente o banco de Usuários: o acesso ocorre por contratos HTTP versionados.

A API de Usuários não armazena senhas, hashes de senha, tokens de acesso ou de renovação, nem dados que pertencem exclusivamente à Identidade.

## 3. Tecnologias e padrões

Tecnologias estabelecidas pelo projeto: C#, .NET 10 LTS, ASP.NET Core Web API, Entity Framework Core e MySQL. A solução de Usuários é independente e segue Clean Architecture. Contratos externos começam em `/api/v1`.

Usuários adota o provedor Oracle Connector/NET `MySql.EntityFrameworkCore` 10.0.12 com EF Core 10, conforme D007 e a avaliação já registrada para Identidade. É uma escolha de pacote/versão, não uma dependência de código entre serviços; Usuários mantém solução, configuração e banco próprios.

Não se propõe adicionar broker, cache distribuído, biblioteca de validação, mecanismo próprio de autenticação ou outra tecnologia sem necessidade demonstrada e aprovação aplicável. A consulta JWKS precisa de cache operacional de chaves; a implementação deve preferir recursos já disponíveis no conjunto de tecnologias selecionado antes de adicionar pacote.

## 4. Visão geral arquitetural

```text
Cliente externo
    |
    v
Intermediário (YARP) -----> API de Usuários (HTTP versionado)
                                  |       ^
                                  |       | JWKS: /.well-known/jwks.json
                                  v       |
                           Banco lógico próprio
                                  ^
                                  |
API de Identidade -- POST /api/v1/usuarios + JWT de serviço
```

A Identidade grava seu cadastro e sua solicitação de criação de perfil em sua própria caixa de saída transacional. A chamada HTTP à API de Usuários usa a mesma chave estável da operação em cada repetição. Não há transação distribuída: a idempotência persistente de Usuários protege o efeito remoto quando a resposta se perde ou a Identidade tenta novamente.

O caminho de criação é autenticado como comunicação entre serviços. Ele não é uma sessão de usuário final e não deve aceitar como equivalente um token de usuário final.

## 5. Estrutura da solução e projetos

Estrutura proposta, seguindo a convenção já usada por Identidade:

```text
Usuarios/
├── Usuarios.sln
├── codigo-fonte/
│   ├── Usuarios.API/
│   ├── Usuarios.Aplicacao/
│   ├── Usuarios.Dominio/
│   └── Usuarios.Infraestrutura/
├── testes/
│   ├── Usuarios.Dominio.Testes/
│   ├── Usuarios.Aplicacao.Testes/
│   ├── Usuarios.Infraestrutura.Testes/
│   └── Usuarios.API.Testes/
├── documentacao/
├── Dockerfile
└── manifestos/
```

Os nomes finais e a criação dos projetos pertencem ao plano de implementação, não a esta etapa documental. Cada projeto de teste foca a camada correspondente; os testes de API podem hospedar a aplicação em ambiente de teste.

## 6. Clean Architecture e dependências

Direção das dependências:

- API → Aplicação.
- API → Infraestrutura somente para composição de dependências e configuração da hospedagem.
- Aplicação → Domínio.
- Infraestrutura → Aplicação e Domínio.
- Domínio não depende das outras camadas, de HTTP, EF Core, MySQL ou bibliotecas de infraestrutura.

### 6.1 API

Contém controladores, configuração HTTP, autenticação e autorização, serialização, validação de formato/entrada HTTP, OpenAPI/Swagger, verificações de saúde e composição da aplicação. Controladores não implementam regras de negócio, não acessam repositórios ou banco e não chamam a Identidade diretamente. Delegam aos serviços da Aplicação e convertem o resultado definido por ela em código e resposta HTTP, sem reinterpretar regras.

### 6.2 Aplicação

Contém serviços/casos de uso, interfaces de repositórios e integrações necessárias, DTOs e o tipo de resultado com `Sucesso`, `Valor` e `Erros`. Serviços orquestram criação, consulta e atualização aprovadas, aplicam regras de negócio e coordenam idempotência e transações por abstrações. Não recebem `DbContext`, não executam SQL e não dependem de controladores.

Todo serviço deve tratar exceções com `try/catch`, registrar falhas técnicas com segurança e não expor detalhes internos. Cancelamento solicitado pelo chamador deve manter a semântica de cancelamento e não ser convertido silenciosamente em sucesso.

### 6.3 Domínio

Contém entidades, identificadores e regras essenciais do perfil, sem dependência de HTTP ou persistência. A primeira versão não deve inventar campos pessoais nem regras de perfil ainda não aprovados. A identidade de origem é um conceito externo pertencente à API de Identidade.

### 6.4 Infraestrutura

Contém o contexto EF Core, mapeamentos, migrations, repositórios, transações, implementação de persistência e o componente de obtenção/cache JWKS necessário à autenticação de serviço. Somente repositórios da Infraestrutura executam operações de negócio no banco. Qualquer exceção imposta por biblioteca de plataforma deve ser mínima, justificada e documentada antes de ser adotada.

## 7. Modelo de domínio

### 7.1 Dados mínimos

O contrato inicial envia apenas `IdentidadeId`. Portanto, o conjunto mínimo conhecido é a referência à identidade e os dados técnicos indispensáveis à persistência e à idempotência. Nome, endereço, telefone, identificador de acesso, preferências, estado de perfil e demais atributos não são definidos e não devem ser acrescentados sem justificativa e aprovação.

### 7.2 Identificador e propriedade

A Identidade é dona do identificador de identidade e gera seu valor. A API de Usuários valida a forma e a presença do identificador, mas não passa a ser sua autoridade geradora. Uma chave estrangeira entre bancos de serviços é proibida.

**Decisão adotada — P1 (D001):** `IdentidadeId` é a chave primária do perfil. Cada perfil corresponde a exatamente uma identidade e cada identidade pode ter no máximo um perfil; a unicidade também é garantida pelo banco. A Identidade continua sendo dona e geradora de `IdentidadeId`. A alternativa de chave própria e seus impactos estão registrados em `DECISOES_TOMADAS_IMPLEMENTACAO_1.md`.

### 7.3 Estado, exclusão e auditoria

O contrato atual não define estados de perfil nem desativação. A primeira versão não deve excluir ou desativar perfis automaticamente e não deve inferir o estado de identidade consultando o banco da Identidade.

**PENDENTE DE APROVAÇÃO — ciclo de vida:** antes de introduzir desativação, exclusão lógica ou física, definir quem pode solicitá-la, o efeito sobre a identidade, retenção e recuperação. Alternativas incluem não oferecer exclusão na primeira versão, desativação lógica após decisão explícita ou exclusão conforme política de retenção. A API não deve prometer sincronização de estados entre serviços sem um contrato próprio.

O perfil inicial não inclui campos além de `IdentidadeId`; a data técnica da operação idempotente pertence ao registro de operação, não acrescenta atributo cadastral. Auditoria de alterações cadastrais e sua retenção dependem de modelo aprovado. Não persistir histórico de dados pessoais sem finalidade e política de acesso/retenção aprovadas.

## 8. Persistência e integridade dos dados

### 8.1 Banco e esquema

Usuários mantém banco lógico, credenciais de conexão, contexto EF Core e migrations próprios. O banco não é exposto a outros serviços. Configurações de conexão são externas e não contêm credenciais versionadas. O menor esquema inicial proposto contém:

- Uma tabela de perfil cuja chave primária é `IdentidadeId`; não há outros campos pessoais na primeira versão.
- Uma tabela de operações idempotentes com chave de operação e `IdentidadeId` associado; a chave é persistida como GUID `char(36)` normalizado. Retenção e atomicidade seguem D002 e D009.

A tabela de operações deve preservar informação suficiente para decidir se uma repetição é a mesma operação ou reutiliza a chave com conteúdo divergente. O header `Idempotency-Key` identifica o evento estável da Outbox. A decisão adotada D005 exige GUID formato `D`, aceita letras hexadecimais maiúsculas/minúsculas e normaliza o valor antes de persistir/comparar. Como o conteúdo de negócio é somente `IdentidadeId`, a comparação usa esse valor diretamente; não se persiste senha, token ou impressão digital criptográfica.

### 8.2 Restrições, índices e integridade

- Chave primária em `IdentidadeId`, garantindo no banco no máximo um perfil por identidade.
- Restrição única para a chave da operação idempotente, conforme D009.
- Índices necessários às consultas aprovadas, sem duplicar índices já cobertos por chaves únicas.
- Chaves estrangeiras somente dentro do banco lógico de Usuários. Nenhuma FK aponta ao banco de Identidade.
- Colunas de identificadores com tipo/tamanho explicitamente compatíveis com o provedor e o contrato; não depender de valores padrão implícitos.

### 8.3 Atomicidade, concorrência e migrations

**Decisão adotada — P9 (D009):** salvar perfil e operação idempotente na mesma transação local. Restrições únicas em `IdentidadeId` e na chave da operação são a garantia final entre instâncias. Em corrida, o repositório relê o estado confirmado e classifica `200` somente se chave e `IdentidadeId` correspondem; caso contrário, `409`.

Semântica de idempotência estabelecida pelo contrato de criação:

1. Chave inédita e identidade sem perfil: criar perfil, registrar operação na transação local D009 e retornar `201 Created`.
2. Mesma chave e mesmo `IdentidadeId` aceito: retornar `200 OK` sem duplicar o perfil.
3. Mesma chave e conteúdo diferente: retornar `409 Conflict`, preservando a operação original.
4. Chave diferente para uma identidade que já possui perfil: retornar `409 Conflict`; não criar perfil adicional.

Essas regras permanecem válidas diante de requisições simultâneas conforme D009. Uma resposta de sucesso perdida pode ser recuperada repetindo exatamente a mesma chave e o mesmo conteúdo; a garantia é persistente, não baseada em memória.

**Decisão adotada — P2 (D002):** registros idempotentes não expiram nem são removidos automaticamente na primeira versão. Isso evita que uma repetição tardia da Outbox, após perda de resposta ou recuperação prolongada, seja confundida com operação nova. Retenção futura precisa preservar unicidade e considerar o perfil existente.

**Decisão adotada — P3 (D003):** `201 Created` na criação e `200 OK` na repetição idempotente, ambos sem corpo e sem `Location`. O cliente atual usa somente o status. Qualquer futura alteração exige alinhamento com a Identidade.

Migrations são geradas e revisadas no projeto de Infraestrutura, versionadas junto à solução e aplicadas por etapa explícita de implantação, não automaticamente na inicialização da API. A verificação de prontidão pode detectar migrations pendentes; não as aplica. Testar migrations contra MySQL real, preferencialmente por Testcontainers ou ambiente equivalente que preserve semântica de índices, transações e concorrência.

## 9. Contratos HTTP e funcionalidades

As rotas usam `/api/v1`. Os nomes JSON do contrato existente, inclusive `IdentidadeId`, permanecem conforme a especificação da Identidade. OpenAPI documentará autenticação, cabeçalhos, validações e respostas sem dados reais ou segredos.

### 9.1 Criar perfil — contrato e validações adotadas

| Item | Definição |
|---|---|
| Método e rota | `POST /api/v1/usuarios` |
| Objetivo | Criar um perfil para a identidade indicada, somente a pedido autenticado da API de Identidade. |
| Autenticação | JWT de serviço emitido pela Identidade, RS256, audiência e emissor esperados configurados externamente, cliente permitido em `sub` e escopo `perfis:criar`. |
| Headers | `Authorization: Bearer <token>`; `Idempotency-Key` com o identificador estável do evento da Outbox. `Content-Type: application/json`. |
| Corpo | Somente `IdentidadeId`, conforme o contrato existente. Não incluir senha, tokens, credenciais, identificador de acesso ou atributos pessoais não acordados. |
| Validações | Corpo e `IdentidadeId` válidos e não vazios; autenticar e autorizar o serviço antes do caso de uso; aplicar as regras de idempotência da seção 8.3. |
| `Idempotency-Key` | Obrigatório e identifica o evento estável da Outbox; validar exatamente um GUID não vazio no formato `D`, aceitando caixa alta/baixa e normalizando para D canônico (D005). |
| Propriedades JSON adicionais | Rejeitar propriedades desconhecidas/duplicadas e casing divergente; contrato v1 aceita somente `IdentidadeId` (D006). |
| `201 Created` | Criação inicial do perfil; sem corpo e sem `Location` (D003). |
| `200 OK` | Repetição com mesma chave e mesmo conteúdo; sem corpo (D003). |
| `400 Bad Request` | Falha permanente de validação do corpo, `IdentidadeId` ou header. |
| `401 Unauthorized` | Falha permanente de autenticação do serviço chamador na classificação atual da Identidade. |
| `403 Forbidden` | Falha permanente de autorização: token autenticado sem o cliente/escopo permitido. |
| `409 Conflict` | Conflito permanente de idempotência ou negócio, conforme as quatro regras formalizadas na seção 8.3. |
| `408 Request Timeout`, `429 Too Many Requests`, `5xx` | Falhas transitórias. Incluir `Retry-After` quando houver uma estimativa segura de nova tentativa. |

O cliente atual da Identidade decide sucesso por `201`/`200` e não lê o corpo. A resposta vazia adotada mantém o contrato simples e não altera esse consumidor. A API de Usuários não adiciona retentativas internas à requisição recebida. A distinção e a consequência operacional de `401`/`403` estão formalizadas na seção 10.3 e em “Pendências de alinhamento com a API de Identidade”.

#### Propriedades JSON não previstas — decisão adotada (D006)

O contrato continua contendo somente `IdentidadeId` como dado de negócio. Há duas alternativas para propriedades adicionais no JSON:

- **Rejeitar:** contrato estrito; sinaliza imediatamente divergência entre emissor e consumidor e impede que campos inesperados sejam aceitos por engano. Aumenta a chance de incompatibilidade se um cliente acrescentar campo sem versionar/negociar; sob a classificação atual, `400` leva a Identidade para falha permanente/revisão.
- **Ignorar:** tolera extensões inofensivas e facilita compatibilidade entre versões, mas pode ocultar erro de serialização ou mudança não acordada e cria ambiguidade sobre campos que parecem aceitos mas não têm efeito.

**Decisão adotada:** rejeitar propriedades não previstas em `v1`, pois o emissor atual é um serviço controlado que envia somente `IdentidadeId` e um contrato estrito torna divergências observáveis. Campos extras nunca são persistidos nem alteram regras de negócio. Testes devem comprovar rejeição de propriedades desconhecidas, duplicadas e com casing divergente.

### 9.2 Consulta de perfil — fora do escopo inicial

Uma futura rota candidata é `GET /api/v1/usuarios/{identidadeId}`; a escolha de chave/identificador do recurso decorre de D001. Nenhuma rota de consulta deve ser habilitada no escopo inicial.

| Item | Definição proposta |
|---|---|
| Objetivo | Consultar o perfil próprio, sem consultar a Identidade. |
| Autenticação | Autenticação de usuário final e autorização de acesso ao próprio perfil; mecanismo, claims e política não foram definidos. Não aceitar o token de serviço `perfis:criar` como autorização de usuário. |
| Entrada | Identificador válido na rota; nenhum segredo na URL ou em logs. |
| Sucesso | `200 OK` com somente os campos cadastrais aprovados; `404 Not Found` quando inexistente, sem expor informação de outras identidades. |
| Erros | `400` para formato inválido; `401` sem autenticação; `403` sem autorização; falhas internas sem detalhes sensíveis. |

Antes de qualquer implementação futura, definir campos retornados, autenticação do usuário, autorização por propriedade do recurso e proteção contra enumeração. O usuário não pode consultar o perfil de outra pessoa apenas por conhecer `IdentidadeId`. O Intermediário não substitui a autorização na API.

### 9.3 Atualização de perfil — fora do escopo inicial

Uma futura rota poderá ser `PUT` ou `PATCH /api/v1/usuarios/{identidadeId}`. Nenhuma rota de atualização deve ser habilitada no escopo inicial. Não há corpo definido porque o contrato de criação só contém `IdentidadeId`.

| Item | Definição proposta |
|---|---|
| Objetivo | Alterar dados cadastrais que forem aprovados para o perfil. |
| Autenticação | Usuário final autorizado a alterar somente o próprio perfil; eventual administração exige política separada. |
| Headers | `Authorization` do mecanismo de usuário final aprovado; `Content-Type: application/json`; concorrência otimista/ETag somente se aprovada no contrato. |
| Entrada/validação | Campos, obrigatoriedade, normalização e validação ficam pendentes do modelo de dados. Nunca aceitar mudança de `IdentidadeId` pelo corpo. |
| Respostas propostas | `200 OK` ou `204 No Content` conforme representação aprovada; `400` validação; `404` perfil inexistente; `409` conflito de concorrência ou regra de negócio; `401`/`403` autenticação/autorização. |

Antes de implementação futura, definir campos permitidos, validações, autenticação, autorização por propriedade do recurso, concorrência e resposta. Nunca permitir que usuário altere o perfil de outra pessoa por conhecer o identificador, nem aceitar alteração do próprio `IdentidadeId`.

### 9.4 Desativar ou excluir

Não faz parte do escopo inicial. Nenhum endpoint de exclusão ou desativação é definido até a aprovação do ciclo de vida, autorização, retenção e efeitos sobre a Identidade. Ver também a seção 7.3.

## 10. Integração com a Identidade

### 10.1 Protocolo e responsabilidade

A única integração inicial definida é HTTP síncrona de criação por `POST /api/v1/usuarios`, acionada pela Outbox da Identidade. A API de Usuários não chama o banco da Identidade nem depende da sua implementação interna. A origem é autenticada por JWT de serviço; o endpoint verifica autorização antes de executar o caso de uso.

O corpo contém apenas `IdentidadeId`. `Idempotency-Key` corresponde ao identificador estável do evento da Outbox, não a uma chave nova por tentativa. A Identidade atual serializa o identificador como GUID e envia a chave em formato GUID `D`; isso é comportamento atual do emissor. A API deve tratar o header conforme o contrato acordado e não assumir outros campos. Alterações de formato devem ser bilaterais e versionadas.

### 10.2 Validação da identidade associada

A API valida presença e formato de `IdentidadeId` e exige um token de serviço autorizado. O token descrito pela Identidade contém o identificador do cliente de serviço em `sub` e o escopo da operação; não contém declaração individual da identidade. A API de Usuários não consulta o banco da Identidade nem outro banco de microsserviço para verificar existência.

**Decisão adotada — P4 (D004):** a Outbox transacional da Identidade e a autenticação/autorização do cliente de serviço são suficientes para a primeira versão; Usuários valida formato e unicidade sem consultar a Identidade. A decisão não permite acesso ao banco alheio. Uma verificação independente futura exige necessidade concreta e contrato bilateral HTTP/criptográfico.

### 10.3 Classificação de falhas e repetição

Compatibilidade obrigatória com a Identidade:

- `201` e `200`: operação concluída; a Identidade pode concluir o evento e ativar a identidade.
- `400`: falha de validação, permanente segundo a classificação atual da Identidade.
- `401`: falha de autenticação do serviço chamador. A Identidade a classifica atualmente como permanente; credencial, emissor (`iss`), audiência (`aud`), assinatura ou configuração incompatíveis podem levar o cadastro para `RevisãoNecessária`.
- `403`: token autenticado, mas cliente/escopo sem autorização. Também é permanente na classificação atual; não repetir indefinidamente uma autorização configurada incorretamente.
- `409`: conflito de idempotência ou negócio, permanente segundo a classificação atual da Identidade.
- `408`, `429`, qualquer `5xx`, timeout ou falha de conexão: transitórios e elegíveis à recuperação; propagar `Retry-After` quando aplicável.
- Os demais `4xx` são classificados pela Identidade como permanentes; não alterar isso unilateralmente. A resposta não pode ser reclassificada silenciosamente como transitória por Usuários.

Se o banco confirmar a criação, mas a resposta se perder, a repetição com a mesma chave e mesmo conteúdo de negócio deve resultar em `200`, sem novo perfil. A resposta vazia é D003; a estratégia de atomicidade e concorrência é D009. Só retornar sucesso idempotente depois de confirmar que a chave e o `IdentidadeId` associados correspondem exatamente à operação já persistida; caso contrário, `409`.

Indisponibilidade do JWKS necessário para validar a requisição é uma falha transitória de infraestrutura: quando não houver chave em cache ainda utilizável, Usuários retorna `503 Service Unavailable` e `Retry-After` se houver estimativa segura. Isso usa o caminho `5xx` que a Identidade já considera transitório. Token comprovadamente inválido ou não autorizado continua em `401`/`403`, com o risco de estado terminal descrito acima.

## 11. Autenticação e autorização

### 11.1 Token de serviço

A Identidade definiu JWT de serviço assinado com RS256, validade máxima de 300 segundos, escopo `perfis:criar`, `sub` identificando cliente de serviço e chaves públicas em `/.well-known/jwks.json`, com rotação por `kid`. A API de Usuários deve validar:

- Assinatura exclusivamente RS256 com chave pública correspondente ao `kid`.
- Emissor (`iss`) e audiência (`aud`) contra valores configurados externamente.
- Validade temporal (`exp`, `nbf` quando presente) e tolerância de relógio configurada de forma conservadora.
- Exatamente uma claim `sub`, uma `scope` e uma `iat`; `iat` é obrigatório e `exp - iat` deve ser maior que zero e não exceder 300 segundos. Claims de serviço ausentes ou duplicadas tornam o token inválido; `sub` ou escopo singular não autorizado recebe `403`.
- Claim de escopo com `perfis:criar` e `sub` exatamente conforme cliente(s) de serviço permitido(s), configurados externamente.
- `iat` obrigatório e diferença `exp - iat` positiva e não superior a 300 segundos, conforme D031.
- Ausência de aceitação de algoritmo alternativo, token expirado, emissor/audiência incorretos ou claims obrigatórias ausentes.

Os valores concretos de emissor, audiência e cliente não estão definidos nesta arquitetura e não devem ser inventados. Usuários não emite nem estende esse token. O limite de 300 segundos é validado por `iat`/`exp` conforme D031.

### 11.2 JWKS, cache e indisponibilidade

O endereço JWKS é configuração externa, não uma URL embutida. A Identidade publica `Cache-Control: public, max-age=60`. Em `kid` desconhecido, atualizar o documento uma vez. Conforme D008, aceitar chaves cacheadas somente dentro do `max-age`; após a expiração, atualizar JWKS antes de confiar na chave.

Ao receber `kid` desconhecido, Usuários atualiza JWKS uma vez. Se a atualização for bem-sucedida e o documento válido não contiver esse `kid`, rejeita o token com `401`. Se não conseguir atualizar por falha de rede, timeout, resposta indisponível (`5xx`) ou documento JWKS inutilizável, retorna `503`; inclui `Retry-After` quando houver previsão segura. Se não houver chave confiável para verificar assinatura, sempre falha fechada: não permite acesso nem relaxa a validação. Após chave encontrada, assinatura, emissor, audiência e validade continuam obrigatórios.

O documento JWKS só aceita chaves RSA de assinatura RS256 com `kid` não duplicado e chave de pelo menos 2048 bits; rejeita qualquer material privado. A chave RSA de validação é transitória; o cache de provedores criptográficos de assinatura fica desativado para evitar reuso após o ciclo de vida dessa chave (D041).

Uma incompatibilidade de configuração que produza token inválido ou cliente não autorizado permanece `401`/`403`, não `503`; isso evita novas tentativas automáticas indefinidas. Corrigir a configuração e reprocessar um evento em `RevisãoNecessária` é responsabilidade operacional pendente da Identidade, não da API de Usuários. A indisponibilidade de JWKS não altera as verificações de vitalidade ou prontidão e não deve reiniciar pods; somente a requisição que não puder ser validada falha.

### 11.3 Separação de identidades

A autenticação de serviço e a eventual autenticação de usuários finais são esquemas/políticas separados. A criação inicial de perfil é exclusiva do cliente de serviço autorizado e do escopo `perfis:criar`. Consulta e atualização não fazem parte do escopo inicial. Tokens de usuário final, se adotados futuramente, exigirão validação e autorização explícita de propriedade do perfil. Não tratar o gateway como fronteira de autorização suficiente.

## 12. Idempotência e concorrência

O registro idempotente e o perfil são persistidos na mesma transação, com unicidade persistente de chave e `IdentidadeId`, conforme D001/D009; locks apenas em memória não são garantia suficiente entre requisições ou instâncias.

Semântica funcional estabelecida para o caso de criação:

1. Chave inédita e identidade sem perfil: criar perfil e registrar operação de modo consistente e responder `201`.
2. Mesma chave e mesmo `IdentidadeId` aceito: não gravar novo perfil; responder `200`.
3. Mesma chave e conteúdo diferente: preservar a operação inicial e responder `409`.
4. Outra chave para `IdentidadeId` já associado a perfil: não criar outro perfil; responder `409` como conflito de negócio.
5. Corrida de duas requisições: constraints persistentes decidem o vencedor; a operação perdedora relê estado confirmado para aplicar as regras 2–4. Nunca converter exceções de unicidade em sucesso artificial.

A comparação do conteúdo considera o dado de negócio `IdentidadeId`; a política de JSON estrito rejeita propriedades extras conforme D006. Não registrar a chave, o JWT, dados pessoais ou corpo sensível em logs. A chave não é segredo de autenticação e não substitui a autenticação do serviço.

## 13. Tratamento de erros e resultados

Os serviços retornam o padrão consistente adotado no projeto: `Sucesso`, `Valor` e `Erros`. A Aplicação define o resultado funcional; controladores fazem apenas a tradução para HTTP. Mensagens externas são estáveis e não revelam exceções, SQL, nomes de tabelas, dados de identidade ou rastreamentos de pilha.

O mapeamento da integração de criação é o estabelecido na seção 9.1 e não pode ser alterado unilateralmente. Falhas inesperadas são registradas com detalhes técnicos seguros e retornam erro apropriado, sem sucesso de fallback. Falhas de dependência de banco ou de chaves devem ser claramente tratadas; indisponibilidade transitória retorna 5xx, enquanto entrada inválida permanece 400 e conflito permanece 409. Corpos de erro padronizados devem ser definidos no plano/contrato sem contradizer a classificação observada pela Identidade.

## 14. Logs e observabilidade

- Logs estruturados, em português, seguindo exatamente `[NomeArquivo.NomeMetodo] Mensagem relevante.`. O escopo estruturado inclui `IdRastreamento` para associar eventos sem registrar identidade pessoal.
- Registrar eventos úteis para correlação, resultado e diagnóstico; não registrar senhas, tokens, segredos, chaves, cabeçalhos de autorização, corpos completos ou dados pessoais desnecessários. A chave idempotente também deve ser omitida ou reduzida a identificador não reversível apropriado.
- Usar níveis adequados: informações operacionais sem conteúdo sensível; warnings para condições recuperáveis/conflitos esperados quando útil; errors para falhas não tratadas ou persistência indisponível.
- Middleware gera/propaga `X-Correlation-Id` usando `Activity.TraceId` quando disponível e, caso contrário, o identificador de requisição ASP.NET. Não confia em IDs arbitrários de cliente para decisões de segurança.
- **Vitalidade (`/health/live`):** verifica apenas se o processo da API está funcionando. Não depende de MySQL nem de JWKS.
- **Prontidão (`/health/ready`):** verifica conectividade ao MySQL, presença do esquema esperado e compatibilidade com a versão da aplicação; conexão indisponível, esquema incompatível ou migrations pendentes tornam a instância não pronta quando essa verificação for tecnicamente confiável. Não executa migrations. Não reprova todas as réplicas exclusivamente por indisponibilidade de JWKS.
- Falha de JWKS afeta somente a validação da requisição que não possa ser verificada, conforme a seção 11.2. No Kubernetes, probes não devem traduzir indisponibilidade externa de JWKS em reinícios; isso evita retirar todas as réplicas prontas ou causar uma cascata de reinicializações.
- A verificação de banco da prontidão não é exceção à regra de acesso por repositório: seguir o padrão já usado pela Identidade, com um adaptador de verificação de saúde na API consumindo a abstração de disponibilidade definida na Aplicação e implementação no repositório da Infraestrutura. Na Identidade, esse repositório usa EF Core `CanConnectAsync` e `GetPendingMigrationsAsync`; para Usuários, o repositório também deve verificar presença/compatibilidade do esquema esperado se o histórico de migrations sozinho não oferecer essa garantia. Toda consulta necessária fica dentro do repositório. A API e a Aplicação não recebem `DbContext` nem executam SQL; nenhuma biblioteca exige exceção direta fora do repositório.
- Middleware mede quantidade e duração HTTP com `System.Diagnostics.Metrics`, usando somente método normalizado e código HTTP como dimensões; não incluir IDs, claims, chaves ou outros valores de alta cardinalidade.
- Preparar instrumentação para futura integração com OpenTelemetry sem tornar essa adoção uma dependência obrigatória desta primeira etapa.

## 15. Segurança

- HTTPS fora de desenvolvimento local; HTTP local só com opt-in explícito e destino loopback, seguindo a restrição já adotada pela integração da Identidade.
- A API valida autenticação e autorização localmente; não confia apenas no fato de a requisição passar pelo Intermediário. A criação inicial é exclusiva do cliente de serviço autorizado e de `perfis:criar`.
- Consulta e atualização de perfil ficam fora do escopo inicial. Não habilitar rotas futuras antes de definir autenticação de usuário, autorização por propriedade do recurso e campos permitidos. Conhecer `IdentidadeId` não autoriza ler ou alterar o perfil de outra pessoa.
- Validar e autorizar cada endpoint; separar política de serviço e de usuário final.
- Configurar `AllowedHosts` e proxies confiáveis; só confiar em headers encaminhados de peers configurados.
- Limitar tamanho de corpo e validar identificadores e cabeçalhos para reduzir abuso. Definir limites de taxa com o Intermediário e/ou na API após avaliar a política distribuída; não assumir limite local como proteção global entre réplicas.
- Segredos, certificados e configurações de conexão fora do código e de arquivos versionados; imagens/container não incluem segredos.
- Não expor detalhes internos em HTTP, logs, verificações de saúde ou OpenAPI de produção.
- Aplicar privilégio mínimo às credenciais de banco e separar bancos lógicos; backups e acesso operacional respeitam a propriedade dos dados.
- Segurança contra enumeração e autorização por perfil são critérios obrigatórios antes de disponibilizar consulta/atualização a clientes externos.

## 16. Estratégia de testes e qualidade

- **Domínio:** invariantes do perfil e unicidade sem dependências de infraestrutura, quando o modelo aprovado estiver definido.
- **Aplicação:** casos de uso, padrão `Sucesso`/`Valor`/`Erros`, validação, classificação de conflitos, tratamento de falhas e delegação a repositórios substitutos.
- **API:** inicialização, contrato OpenAPI, serialização JSON, conversão de resultados, autenticação/autorização e ausência de vazamento de erros.
- **Infraestrutura:** mapeamentos EF Core, migrations, transações e restrições usando MySQL real ou Testcontainers; não substituir testes essenciais de concorrência por banco em memória.
- **Idempotência:** mesma chave/conteúdo sequencial e concorrente, mesma chave/conteúdo diferente, chave diferente para identidade existente, resposta perdida seguida de repetição e retenção sem expiração; testar atomicidade e rollback.
- **Contrato com Identidade:** confirmar `POST`, header e corpo contendo o campo de negócio `IdentidadeId`; testar GUID `D` estrito/normalização e rejeição de propriedades adicionais; cobrir `201`/`200` sem corpo, `400`, `401`, `403`, `408`, `409`, `429` e `5xx`; validar ponta a ponta quando as duas APIs estiverem disponíveis.
- **JWT/JWKS:** RS256 válido, assinatura inválida, `iss`, `aud`, `sub`, escopo, expiração, `kid` desconhecido com atualização única, rotação com chaves sobrepostas, cache válido e expirado, JWKS indisponível e sem chave utilizável. Verificar `401`/`403` de autenticação/autorização e `503` transitório de infraestrutura, com `Retry-After` quando conhecido.
- **Resiliência operacional:** garantir que falha de JWKS não altere prontidão/vitalidade nem reinicie pods; prontidão testa MySQL/esquema compatível; vitalidade não consulta dependências externas.
- **Testes de usuário final:** só após aprovação do mecanismo e da política de propriedade do perfil.

## 17. Docker e implantação

A API será implantável independentemente da Identidade e do Intermediário. A proposta segue o padrão já usado no serviço existente: Dockerfile multi-stage para .NET 10, imagem de runtime mínima, execução sem privilégios e sem segredos embutidos; Docker Compose próprio para desenvolvimento local com banco lógico/volume de Usuários separado. O Compose de Usuários não deve iniciar outros microsserviços como dependência obrigatória.

Em Kubernetes, implantação, recurso `Service`, verificações de integridade, recursos computacionais e configuração pertencem aos manifestos próprios de Usuários. MySQL pode permanecer externo ao pod/cluster. Réplicas compartilham apenas o banco lógico de Usuários e dependências de chave públicas necessárias; não dependem de estado idempotente em memória. Segredos são provisionados pelo ambiente e não versionados. Migrations são executadas por processo/etapa controlada antes de disponibilizar a nova versão, não por todas as réplicas na inicialização.

## 18. Configurações externas

Os nomes abaixo são categorias/chaves propostas, não valores definidos. Nenhum emissor, audiência ou identificador de cliente deve ser inferido ou fixado como padrão.

| Categoria | Configuração externa necessária |
|---|---|
| Banco | Servidor, porta, nome do banco lógico de Usuários, usuário e segredo de conexão; não versionar credenciais. |
| JWT de serviço | Endereço do JWKS da Identidade; emissor esperado; audiência esperada; `sub`/cliente(s) permitido(s); escopo obrigatório; política de cache/relógio. Os valores devem ser acordados com Identidade. |
| Hospedagem | Ambiente, `AllowedHosts`, portas/endpoints e configuração de proxy confiável. |
| HTTP | Limites de corpo/tempo e, quando aprovado, limites de taxa e cabeçalhos de correlação. |
| Operação | Nível/formato de logs, retenção, métricas, limites de health check e identificação da instância sem dados pessoais. |
| Segurança | Localização/gerenciamento de segredos e certificados eventualmente necessários; nenhum segredo em configuração versionada. |

Validar configurações obrigatórias na inicialização sem imprimir valores secretos. A falta de configuração essencial não pode resultar em autenticação permissiva ou em operação com banco incorreto.

## 19. Classificação das decisões arquiteturais

Esta seção separa fatos do projeto/código, requisitos explicitamente determinados para esta revisão e propostas que continuam sem aprovação. A presença de uma proposta neste documento não autoriza sua implementação.

### A. Decisões estabelecidas pelo projeto, contrato atual ou requisitos explícitos desta revisão

- Três aplicações independentes — Intermediário, Identidade e Usuários —, cada qual dona exclusiva dos próprios dados; a comunicação entre Identidade e Usuários ocorre por HTTP, sem compartilhamento de tabelas ou consultas diretas entre bancos.
- C#, .NET 10 LTS, ASP.NET Core Web API, MySQL, Entity Framework Core e Clean Architecture; cada API tem solução e ciclo de implantação próprios.
- O ponto de integração é `POST /api/v1/usuarios`, com `IdentidadeId` como único campo de negócio e `Idempotency-Key` associado ao identificador estável do evento Outbox. Um perfil por identidade e a restrição de unicidade de `IdentidadeId` no banco são requisitos. O emissor atual serializa o corpo com somente `IdentidadeId` e forma a chave com `Guid.ToString("D")`; a forma D é comportamento observado do código, ainda não uma exigência formal do contrato.
- A Identidade persiste identidade, registro de idempotência, reserva da chave e evento Outbox na mesma transação local e chama Usuários por HTTP. Não há transação distribuída. O cliente HTTP atual não faz tentativas próprias, usa timeout inicial de 10 segundos e propaga `Retry-After` quando recebido.
- O contrato atual usa `201`/`200` como sucesso, `400` como validação e `409` como conflito; `408`, `429` e `5xx` são transitórios. O código da Identidade classifica os demais status como falha permanente, incluindo `401` e `403`; ambos podem encaminhar a identidade a `RevisãoNecessária`. O cliente atual ignora corpos de resposta e considera o status.
- A semântica funcional de criação/idempotência exigida é: `201` na criação, `200` na repetição da mesma chave e conteúdo, `409` para chave reutilizada com conteúdo diferente e `409` para outra chave quando já existe perfil; uma identidade não pode ter mais de um perfil. As respostas vazias, formato GUID D estrito e persistência concorrente foram decididos em D003, D005 e D009.
- O token de serviço da Identidade usa RS256, `scope=perfis:criar`, `sub` configurado como cliente de serviço, `iss`, `aud`, `iat`, `exp`, validade de até 300 segundos e `kid`; o JWKS está em `/.well-known/jwks.json`, publica `Cache-Control: public, max-age=60` e pode conter chaves atuais e anteriores. Valores de emissor, audiência, cliente e endereço são configurações externas, nunca valores presumidos.
- Usuários valida RS256, `iss`, `aud`, `iat`, `exp`, `nbf`, `kid`, `sub` autorizado e escopo; valida duração do token em até 300 segundos (D031). `401` representa autenticação inválida, `403` serviço autenticado sem política, `503` indisponibilidade transitória de JWKS sem chave utilizável.
- Para Usuários, a autenticação do serviço é independente da autenticação futura de usuários finais. Requisição sem autenticação válida recebe `401`; serviço autenticado sem autorização recebe `403`. Token inválido não concede acesso.
- Falha de infraestrutura que impeça a obtenção da chave JWKS necessária, sem chave confiável ainda utilizável, deve falhar fechada com `503` e `Retry-After` quando houver previsão segura. A indisponibilidade de JWKS não reprova vitalidade/prontidão nem deve causar reinícios de pods.
- Persistência de negócio é acessada por Repositórios da Infraestrutura. A vitalidade não depende do banco; a prontidão verifica banco/esquema sem aplicar migrations. Não há exceção para acesso da API ou Aplicação a `DbContext`.
- Somente criação de perfil está no escopo da primeira versão. Não criar campos pessoais não contratados; consultas, atualizações, exclusão/desativação, administração e autenticação de usuário final ficam fora do escopo inicial.
- As convenções do `CONTEXTO_PROJETO.md` prevalecem: identificadores próprios e textos em português, serviços com `try/catch`, resultados `Sucesso`/`Valor`/`Erros`, mensagens `[NomeArquivo.NomeMetodo] Mensagem relevante.` e ausência de dados sensíveis em logs.

### B. Decisões resolvidas durante esta execução

As propostas P1–P9 foram resolvidas sob a autorização de implementação desta solicitação. As decisões subsequentes de implementação, impactos, reversibilidade e referências à proposta original estão registradas em [DECISOES_TOMADAS_IMPLEMENTACAO_1.md](./DECISOES_TOMADAS_IMPLEMENTACAO_1.md).

| Proposta original | Decisão adotada | Registro |
|---|---|---|
| P1 — chave primária do perfil | `IdentidadeId` é a chave primária; unicidade também é garantida no banco. | D001 |
| P2 — retenção de idempotência | Não expirar nem apagar automaticamente na primeira versão. | D002 |
| P3 — resposta de sucesso | `201`/`200` sem corpo e sem `Location`. | D003 |
| P4 — confiança na Outbox | Outbox transacional + cliente autorizado bastam; sem consulta à Identidade. | D004 |
| P5 — formato da chave | GUID `D`, aceita caixa alta/baixa, normaliza e persiste canonicamente. | D005 |
| P6 — propriedades JSON adicionais | Rejeitar propriedades desconhecidas, duplicadas e casing divergente. | D006 |
| P7 — provedor MySQL | Oracle Connector/NET `MySql.EntityFrameworkCore` 10.0.12; sem dependência de projeto da Identidade. | D007 |
| P8 — cache JWKS | Honrar `max-age=60`; não aceitar cache vencido; sem chave utilizável, `503`. | D008 |
| P9 — concorrência idempotente | Uma transação local, chave de operação única e restrições de identidade. | D009 |

A validação também exige `iat` e limita `exp - iat` a 300 segundos (D031). O JWT e a publicação/carga JWKS têm testes específicos de rotação e claims.

### C. Pendências futuras fora do escopo inicial

Campos pessoais; autenticação de usuários finais; consulta e atualização de perfil; exclusão/desativação; auditoria cadastral; administração de perfis; e política de retenção de dados do perfil. Nenhuma dessas capacidades deve ser antecipada no plano inicial. A política de retenção de **idempotência** foi definida em D002 e não se confunde com retenção cadastral futura.

## 20. Portões de execução e pendências futuras

Não há propostas P1–P9 pendentes para as etapas desta versão; as decisões estão registradas como D001–D009. As etapas ainda dependem dos critérios técnicos e testes do plano, não de nova escolha entre essas alternativas.

Continuam fora do escopo inicial os itens da seção 19.C. A correção/reprocessamento de `RevisãoNecessária` não é responsabilidade de Usuários; o fluxo correspondente permanece pendência operacional/de implementação da Identidade (seção 21).

## 21. Pendências de alinhamento com a API de Identidade

### Problema identificado e risco

A API de Usuários precisa distinguir falhas transitórias de JWKS de tokens inválidos e de erros de configuração. A classificação atual da Identidade transforma respostas `401` e `403` em falhas permanentes; o processador encaminha `FalhaPermanente`, `Validacao` e `Conflito` para `RevisãoNecessária`. Assim, um token rejeitado por divergência de emissor/audiência, `kid`, credencial ou cliente/escopo pode tornar um cadastro legítimo inativo até intervenção. Repetir automaticamente qualquer `401`/`403` indefinidamente seria igualmente incorreto: não corrige configuração e cria novas tentativas sem limite útil.

### Comportamento atual verificado no código

- `IntegracaoHttpUsuarios.MapearResposta` em `Identidade/codigo-fonte/Identidade.Infraestrutura/IntegracaoHttpUsuarios.cs` trata `201`/`200` como sucesso, `400` como validação, `409` como conflito e `408`/`429`/`5xx` como transitórios, extraindo `Retry-After` nesses casos. Outras respostas — incluindo `401` e `403` — caem no caso genérico `FalhaPermanente`.
- `ServicoProcessamentoCaixaSaida` em `Identidade/codigo-fonte/Identidade.Aplicacao/Servicos/ServicoProcessamentoCaixaSaida.cs` encaminha categorias permanentes, validação e conflito para `RevisãoNecessária`; as demais categorias são agendadas novamente.
- `Identidade/testes/Identidade.Infraestrutura.Testes/TestesIntegracaoHttpUsuarios.cs` verifica explicitamente `403` como permanente; não foi encontrado caso explícito equivalente para `401`, embora o mapeamento genérico o torne permanente.
- Erro local ao preparar/emitir o JWT de serviço é capturado pelo `catch` geral do cliente e convertido em categoria `Interna`, que o processador atual reagenda. Isso não é a mesma situação de um `401`/`403` remoto e não prova que toda falha de configuração terá o mesmo destino.
- O endpoint JWKS da Identidade, `Identidade/codigo-fonte/Identidade.API/Controladores/ChavesPublicasController.cs`, publica `Cache-Control: public, max-age=60` em sucesso e retorna `503` quando não consegue disponibilizar chaves; atualmente esse `503` não inclui `Retry-After`.
- O cliente ignora corpo de resposta e classifica pelo status. Portanto, mensagens/códigos de erro em um corpo, isoladamente, não alteram a classificação atual.

### Comportamento recomendado e alinhamento

1. Usuários responde `401` para token inválido/expirado, emissor/audiência/assinatura incorretos ou `kid` comprovadamente ausente de um JWKS obtido com sucesso; `403` para token autenticado sem cliente/escopo autorizado. Ambos permanecem permanentes sob o comportamento atual da Identidade e exigem correção operacional e reprocessamento controlado.
2. Se não houver chave JWKS em cache ainda utilizável e o endpoint não puder ser consultado ou produzir documento inutilizável, Usuários falha fechada com `503`, adicionando `Retry-After` quando houver estimativa segura. A Identidade já classifica `5xx` como transitório e lê `Retry-After`; esse caminho permite recuperação de indisponibilidade sem aceitar token não validado.
3. Não alterar unilateralmente o status de `401`/`403` nem tratá-los como transitórios por padrão. Após corrigir emissor/audiência/cliente/chave, o reprocessamento da mesma operação/chave precisa de procedimento controlado. Na busca realizada não foi identificado endpoint ou fluxo implementado para retirar um evento de `RevisaoNecessaria` e reprocessá-lo; essa capacidade operacional permanece pendente de definição/implementação na Identidade.
4. Se o projeto desejar futuramente reprocessamento automático de falhas operacionais de autenticação, definir bilateralmente uma classificação estruturada e limitada, uma política de tentativas/espera progressiva/limite e uma forma de sair de `RevisãoNecessária`. Não fazer o cliente repetir para sempre; `401`/`403` sem diferenciação continuarão permanentes. Para indisponibilidade temporária de chaves, manter `503`/`Retry-After` como resposta transitória.

### Arquivos potencialmente envolvidos em alteração futura

- `Identidade/codigo-fonte/Identidade.Infraestrutura/IntegracaoHttpUsuarios.cs` — classificação HTTP e interpretação de `Retry-After`/eventual contrato de erro estruturado.
- `Identidade/codigo-fonte/Identidade.Aplicacao/Servicos/ServicoProcessamentoCaixaSaida.cs` — política de reprocessamento, espera progressiva e transição para revisão.
- `Identidade/codigo-fonte/Identidade.Infraestrutura/Seguranca/FonteChavesJwt.cs` e `EmissorTokenServico.cs` — emissão/configuração local do token de serviço, se necessário.
- `Identidade/codigo-fonte/Identidade.API/Controladores/ChavesPublicasController.cs` — `Retry-After` ou metadados operacionais no `503` do JWKS, se acordado.
- `Identidade/testes/Identidade.Infraestrutura.Testes/TestesIntegracaoHttpUsuarios.cs` e testes de `ServicoProcessamentoCaixaSaida` — expectativas explícitas para `401`, `403`, `503`, novas tentativas e reprocessamento limitado.
- `Identidade/documentacao/ARQUITETURA.md` e `Identidade/documentacao/PLANO_IMPLEMENTACAO_1.md` — contrato e plano bilateral, caso a política seja alterada.

## 22. Compatibilidade, divergências e limites da verificação

A arquitetura da Identidade e o emissor HTTP atual concordam quanto a `POST /api/v1/usuarios`, corpo somente com `IdentidadeId`, header `Idempotency-Key` e respostas `201`/`200` como sucesso. O código envia a chave por `Guid.ToString("D")`, serializa apenas `IdentidadeId`, não executa retentativas HTTP próprias e interpreta sucesso pelo status, sem ler corpo. `400` e `409` são permanentes; `408`, `429` e `5xx` são transitórios e `Retry-After` é extraído. O timeout configurado é inicialmente 10 segundos.

**Divergência operacional explicitada:** os documentos já descreviam genericamente outros `4xx` como permanentes; o código confirma que isso inclui `401`/`403`, e os testes só verificam explicitamente `403`. O processador move essas categorias para `RevisãoNecessária`. O caso de erro local ao emitir token tem categoria `Interna` e é reagendado pelo caminho não permanente; portanto, emissão local e rejeição remota não devem ser descritas como comportamento idêntico.

O código atual da Outbox persiste identidade, registro de idempotência, reserva e evento na mesma transação local (`RepositorioIdentidade.TentarSalvarCadastroPendenteAtomico`); a chamada posterior ocorre por HTTP. O emissor de JWT usa RS256 e define `sub`, `scope=perfis:criar`, `jti`, `iat`, `iss`, `aud`, `exp` e `kid`; emissor, audiência, cliente, arquivo de chave e `kid` são configurações externas. O JWKS agrega chaves públicas atuais/anteriores, publica `max-age=60` e responde `503` em falha sem `Retry-After` no código atual. A API de Usuários não existe no workspace, então o consumidor JWKS e o contrato não foram exercitados ponta a ponta.

Os testes atuais confirmam esses limites: os testes da Identidade `TestesIntegracaoHttpUsuarios` verificam token de serviço RS256/declarações, chave GUID `D`, corpo somente com `IdentidadeId`, respostas HTTP, `Retry-After`, timeout e falha de conexão; somente `403`, não `401`, tem asserção explícita de falha permanente. `TestesInicializacaoApi` valida publicação JWKS com cache de 60 segundos. Na solução de Usuários, `TestesServicoConsultaChavesPublicas` valida cache, atualização forçada e chaves públicas; `TestesAutenticacaoServico` valida JWT e status de autenticação/autorização; `TestesIntegracaoHttpMySql` valida rotas reais por TestServer com persistência MySQL/Testcontainers, resposta perdida/repetição e conflitos; `TestesRepositorioPerfisIntegrado` valida concorrência MySQL.

O repositório de disponibilidade da Identidade implementa `CanConnectAsync` e `GetPendingMigrationsAsync`; essa verificação não detecta por si só uma tabela/coluna removida manualmente se o histórico ainda indicar todas as migrations aplicadas. A prontidão de Usuários complementa isso com verificação de metadados no repositório (D027). O contrato HTTP entre os processos não foi exercitado ponta a ponta nesta execução: os testes da Identidade usam handler substituto e os testes HTTP de Usuários usam um provedor JWKS de teste; o processo/ambiente real da Identidade não estava provisionado para o endpoint local. Essa limitação não altera a avaliação separada do emissor e do consumidor. Também não foi encontrado fluxo de reprocessamento de eventos já em `RevisaoNecessaria` na Identidade.

O Intermediário continua responsável pelo roteamento; Identidade permanece dona das identidades e credenciais; Usuários é dona dos perfis. Nenhum acesso direto a banco de outro microsserviço é introduzido.
