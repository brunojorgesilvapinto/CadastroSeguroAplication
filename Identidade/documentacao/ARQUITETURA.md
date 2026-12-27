# Arquitetura da API de Identidade

> **Idioma e nomenclatura:** o idioma oficial é português brasileiro. Identificadores próprios, documentação, comentários, mensagens e exemplos devem ser escritos em português; nomes obrigatórios de APIs, bibliotecas, protocolos, padrões externos e ferramentas permanecem conforme exigidos tecnicamente.

## 1. Objetivo e responsabilidades

A API de Identidade é responsável pelo cadastro de identidades, autenticação, gerenciamento de credenciais e emissão e validação de tokens. Também orquestra, por HTTP, a criação do perfil correspondente na API de Usuários.

Cada microsserviço é proprietário exclusivo dos próprios dados e banco. A API de Identidade não consulta o banco da API de Usuários, e a API de Usuários não consulta o banco da API de Identidade. A integração entre elas ocorre exclusivamente por HTTP.

Somente identidades no estado `Ativo` podem autenticar e receber tokens.

## 2. Tecnologias e solução

Tecnologias definidas: C#, .NET 10 LTS, ASP.NET Core Web API, Entity Framework Core e MySQL. A API de Identidade possui solução, ciclo de desenvolvimento, testes, Dockerfile e manifestos Kubernetes próprios.

Estrutura sugerida:

```text
Identidade/
├── Identidade.sln
├── codigo-fonte/
│   ├── Identidade.API/
│   ├── Identidade.Aplicacao/
│   ├── Identidade.Dominio/
│   └── Identidade.Infraestrutura/
├── testes/
│   ├── Identidade.Dominio.Testes/
│   ├── Identidade.Aplicacao.Testes/
│   ├── Identidade.Infraestrutura.Testes/
│   └── Identidade.API.Testes/
├── documentacao/
├── Dockerfile
└── manifestos/
```

## 3. Arquitetura limpa e responsabilidades

A direção das dependências é:

- **API → Aplicação**.
- **API → Infraestrutura**, exclusivamente para a composição das dependências (injeção de dependência).
- **Aplicação → Domínio**.
- **Infraestrutura → Aplicação e Domínio**.
- **Domínio** permanece independente das demais camadas.

### API

Contém controladores, configuração HTTP, documentação OpenAPI/Swagger, conversão dos resultados da Aplicação em respostas HTTP e composição da injeção de dependência. Controladores não implementam regras de negócio, não acessam banco de dados e não chamam a API de Usuários diretamente.

O processo periódico da caixa de saída é hospedado pela aplicação ASP.NET Core por meio de um `BackgroundService`. Esse componente funciona como adaptador de hospedagem e invoca o caso de uso da Aplicação responsável pelo processamento periódico.

### Aplicação

Contém Serviços, casos de uso, objetos de transferência de dados, contratos do padrão de resultados, interfaces de Repositório e a interface da integração HTTP com a API de Usuários.

A **Aplicação coordena o processamento da caixa de saída**: seleciona, por meio das abstrações disponíveis, as operações elegíveis; solicita a reivindicação por concessão temporária; coordena a chamada à API de Usuários; classifica o resultado; e solicita as atualizações correspondentes da identidade e da mensagem. A orquestração do cadastro também pertence à Aplicação.

Todas as operações de Serviço retornam o padrão de resultados com `Sucesso`, `Valor` e `Erros`. Serviços implementam tratamento com `try/catch`, registram erros técnicos de forma segura e não expõem detalhes internos ao consumidor da API.

### Domínio

Contém entidades, estados, regras e conceitos centrais de identidade, credenciais e cadastro, sem dependências de HTTP, persistência ou plataformas de infraestrutura.

### Infraestrutura

Implementa os Repositórios, o acesso a dados via EF Core/MySQL, migrações, a interface HTTP da Aplicação e os contratos de infraestrutura necessários para recuperação.

A **Infraestrutura implementa persistência, concessões temporárias e acesso aos dados**. Ela implementa as operações atômicas necessárias para reivindicar mensagens, renovar ou expirar concessões temporárias e persistir as transições. Não decide regras de negócio nem coordena os casos de uso.

**Exceção técnica delimitada:** o provedor oficial `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` recebe o `ContextoIdentidade` diretamente por `PersistKeysToDbContext`, conforme o contrato da biblioteca para a tabela `DataProtectionKeys`. Esse componente de plataforma acessa o banco sem passar por um Repositório; nenhum Controller ou Serviço da Aplicação recebe `DbContext`, e o acesso a dados de negócio continua exclusivo dos Repositórios. A exceção fica restrita ao armazenamento do key ring e não deve ser ampliada para outras consultas ou gravações.

## 4. Caixa de saída transacional e fluxo de cadastro

A comunicação entre Identidade e Usuários envolve bancos independentes, portanto não há transação distribuída entre os dois serviços. A Identidade utiliza caixa de saída transacional para garantir que a criação da identidade e a solicitação persistente de criação do perfil sejam gravadas juntas no banco da Identidade.

### 4.1 Persistência inicial

Em uma única transação local, a Identidade persiste:

1. A identidade no estado `Pendente`.
2. O registro de idempotência da solicitação de cadastro.
3. Uma mensagem caixa de saída para solicitar a criação do perfil na API de Usuários.
4. O verificador e a forma protegida de recuperar o segredo de consulta do cadastro, conforme a seção 8.

Se a transação falhar, nenhum desses itens deve ser considerado confirmado. A mensagem caixa de saída contém o identificador estável da identidade e somente os dados mínimos necessários para criar o perfil. Não deve conter senha, token de acesso, token de renovação ou segredo de consulta em texto puro.

### 4.2 Tentativa síncrona

Após a confirmação da transação local, a Aplicação tenta processar a mensagem no fluxo da requisição, com no máximo **duas tentativas HTTP síncronas no total**, incluindo a primeira. A reivindicação por concessão temporária é compartilhada com o processo periódico para impedir que o processo de recuperação e a requisição processem simultaneamente a mesma mensagem.

- Se a API de Usuários confirmar a criação do perfil, inclusive por uma resposta idempotente válida, a Aplicação solicita a atualização da identidade para `Ativo` e da mensagem para concluída, na mesma transação local. A API responde **HTTP 201 (Criado)**.
- Se as tentativas síncronas se esgotarem por falha transitória, a identidade permanece `Pendente` e será recuperada pelo processo em segundo plano. A API responde **HTTP 202 (Aceito)**, informando explicitamente o estado `Pendente`.
- Se a API de Usuários retornar uma falha permanente, a identidade passa a `RevisãoNecessária` e a mensagem é encaminhada para revisão. A API responde **HTTP 202 (Aceito)**, informando explicitamente o estado `RevisãoNecessária`.

HTTP 202 indica que a solicitação foi aceita, mas o cadastro não está concluído. A resposta inclui uma referência para consulta segura do estado. O controlador apenas representa o resultado definido pela Aplicação.

### 4.3 Falhas parciais

Se a API de Usuários criar o perfil, mas a resposta se perder ou a Identidade falhar antes de persistir a confirmação local, a mensagem poderá ser processada novamente após a expiração da concessão temporária. A chamada repetida usa os mesmos identificadores idempotentes. A API de Usuários confirma a operação existente sem criar perfil duplicado; a Identidade então pode concluir a mensagem e ativar a identidade.

## 5. Estados da identidade e da mensagem caixa de saída

Estados da identidade:

- **`Pendente`:** o perfil ainda não foi confirmado pela API de Usuários. Não pode autenticar.
- **`Ativo`:** o perfil foi confirmado. Pode autenticar e receber tokens.
- **`RevisãoNecessária`:** ocorreu uma falha permanente que requer intervenção ou correção. Não pode autenticar.

O estado da mensagem caixa de saída é separado do estado da identidade. O ciclo operacional inclui mensagens disponíveis para processamento, reivindicadas/em processamento, concluídas ou encaminhadas para revisão. Campos persistidos incluem, no mínimo, data de disponibilidade da próxima tentativa, contagem de tentativas e dados da concessão temporária. A conclusão bem-sucedida atualiza a mensagem e a identidade na mesma transação local.

## 6. Processo de recuperação em segundo plano

Um `BackgroundService` hospedado na API executa o ciclo de consulta a cada **30 segundos**, usando configuração externa. Em cada ciclo, invoca o caso de uso da Aplicação para processar mensagens elegíveis. A Aplicação coordena o fluxo; a Infraestrutura executa as operações de banco, reivindicação e concessão temporária.

### 6.1 Reivindicação e concorrência

A Infraestrutura reivindica cada mensagem com operação atômica no banco da Identidade, usando concessão temporária persistente com identificador da instância, prazo de expiração e versão ou token de controle. Bloqueios exclusivamente em memória não são suficientes.

1. Uma instância reivindica uma mensagem elegível; outras instâncias não podem processá-la enquanto a concessão temporária estiver válida.
2. A chamada HTTP ocorre fora da transação curta de reivindicação.
3. A atualização do resultado verifica que a concessão temporária ainda pertence à instância/processamento que a reivindicou.
4. Se o processo cair, a concessão temporária expira e a mensagem pode ser reivindicada novamente.
5. A idempotência na API de Usuários cobre o caso em que a chamada remota foi concluída, mas a Identidade não conseguiu gravar o resultado.

A concessão temporária deve ter duração compatível com o tempo limite HTTP. Se necessário, pode ser renovada. A implementação deve proteger contra atualizações tardias de uma instância cuja concessão temporária já expirou, por exemplo, verificando versão ou token de controle por versão.

### 6.2 Espera progressiva, variação aleatória e configurações

Os parâmetros iniciais são:

| Configuração | Valor inicial |
|---|---:|
| Número máximo de tentativas HTTP síncronas | 2 (incluindo a primeira) |
| Intervalo inicial entre tentativas | 5 segundos |
| Fator de crescimento | 2 |
| Intervalo máximo de espera progressiva | 15 minutos |
| Variação aleatória | Habilitada |
| Intervalo de consulta da caixa de saída | 30 segundos |

O atraso aumenta progressivamente, limitado ao intervalo máximo, e recebe variação aleatória para evitar que várias instâncias repitam chamadas ao mesmo tempo. A primeira tentativa é imediata; após uma falha transitória, a próxima tentativa usa o intervalo inicial. As novas tentativas, inclusive as realizadas em segundo plano, respeitam o intervalo calculado e o campo de disponibilidade persistido.

A consulta ocorre a cada 30 segundos, mas uma mensagem só é processada quando sua próxima tentativa está vencida. O processo de recuperação pode processar mensagens vencidas em lotes limitados. Deve respeitar `Retry-After` quando aplicável, sem ultrapassar os limites operacionais configurados.

Falhas transitórias mantêm o cadastro `Pendente` e são reagendadas; as duas tentativas síncronas não limitam a recuperação em segundo plano. Falhas permanentes movem o cadastro para `RevisãoNecessária`. Idade e número de tentativas podem gerar alertas, mas não transformam automaticamente uma falha transitória em permanente.

### 6.3 Externalização das configurações

Todos os parâmetros listados — tentativas síncronas, intervalo inicial, fator de crescimento, intervalo máximo, habilitação de variação aleatória e intervalo de consulta — devem ser externalizados. Não devem estar fixados no código. A configuração usada deve ser validada na inicialização; valores inválidos devem impedir a inicialização ou ser reportados conforme política operacional segura.

Segredos, credenciais de serviço, chaves de assinatura e chaves de proteção/criptografia também permanecem externos ao código-fonte.

## 7. Idempotência

### 7.1 Cadastro na API de Identidade

O cliente fornece uma chave de idempotência global à API de Identidade. A Identidade armazena somente o resumo SHA-256 da chave, associado à impressão digital da solicitação e à identidade criada. A validade é de 24 horas a partir da criação, não é renovada por consultas ou repetições. Cadastros que ainda estejam `Pendente` continuam protegidos mesmo após esse prazo.

- Mesma chave e mesmo conteúdo: retornar a operação já existente e seu estado atual, sem criar identidade ou mensagem caixa de saída adicionais.
- Mesma chave com conteúdo diferente: retornar conflito e preservar o cadastro original.
- Chaves diferentes para uma identidade já existente: aplicar as regras de unicidade do domínio; não criar identidade duplicada.

A impressão digital não deve exigir persistência do corpo da requisição em texto puro nem expor a senha. A chave não deve aparecer em logs. Os registros históricos não são removidos automaticamente. Após o prazo, uma nova solicitação pode substituir a reserva da chave apenas se o cadastro anterior já não estiver `Pendente`; o registro histórico permanece. A resposta idempotente de uma operação incompleta deve manter a mesma referência segura de consulta, conforme a seção 8.

A impressão digital da solicitação usa HMAC-SHA-256 com chave Base64 externa ao repositório, com no mínimo 256 bits. A representação canônica versionada inclui o identificador de acesso normalizado e a senha; a chave de idempotência é excluída da carga, pois é usada separadamente para localizar a operação. A versão inicial da representação é `1`.

O identificador de acesso é normalizado com letras maiúsculas invariantes antes de ser persistido e consultado. A coluna usa a collation MySQL `utf8mb4_0900_as_ci` e índice único, de modo que o banco também aplica comparação sem distinção entre maiúsculas e minúsculas, preservando distinção de acentos.

### 7.2 Criação do perfil na API de Usuários

A operação HTTP da Identidade contém o identificador estável da identidade e o identificador estável da mensagem caixa de saída. A API de Usuários deve persistir o perfil e o registro de idempotência na mesma transação local e aplicar restrições únicas ao identificador da identidade e ao identificador da operação.

- Repetição do mesmo identificador de operação com o mesmo conteúdo: retornar resultado equivalente ao original sem criar perfil duplicado.
- Mesmo identificador de operação com conteúdo divergente: retornar conflito.
- Perfil já existente para a identidade: retornar sucesso idempotente quando corresponder à mesma operação; não criar outro perfil.

A Identidade só marca o cadastro como `Ativo` após receber confirmação compatível com o contrato idempotente da API de Usuários.

## 8. Consulta segura do estado do cadastro

A consulta do estado não depende de autenticação pela identidade, pois estados `Pendente` e `RevisãoNecessária` não podem autenticar. Ela usa um **segredo aleatório separado da chave de idempotência**.

O segredo deve ter entropia suficiente, ser transmitido somente por canal seguro e nunca ser registrado em logs. A Identidade armazena um verificador protegido para validá-lo. Para permitir que uma repetição idempotente recupere a mesma resposta mesmo se o cliente não recebeu a resposta original, a proposta é manter também uma cópia criptografada do segredo, protegida por chave externa; a cópia criptografada deve ser removida conforme a política de retenção. O segredo nunca deve ser persistido em texto puro.

#### Decisões aprovadas para a proteção do segredo

- O segredo é aleatório, contém 256 bits, e seu verificador é SHA-256; a verificação compara os valores em tempo constante.
- A cópia recuperável é protegida pelo ASP.NET Core Data Protection, com o propósito `Identidade.SegredoConsulta.v1` e `Application Name` estável `Identidade`.
- Em desenvolvimento, o key ring persistente fica em `LocalApplicationData/AplicacaoCadastro/Identidade/ChavesProtecao`, fora do repositório; `ProtecaoDados:DiretorioChavesLocal` pode substituir esse caminho.
- Em implantação, o key ring fica na tabela dedicada `DataProtectionKeys`, persistida por EF Core no MySQL compartilhado pelas réplicas.
- As chaves do key ring são protegidas por certificado PFX externo. Caminho e senha do certificado atual são fornecidos por `ProtecaoDados__Certificado__Caminho` e `ProtecaoDados__Certificado__Senha`. Certificados anteriores, necessários durante rotação, são configurados em `ProtecaoDados__CertificadosAnteriores__{índice}__Caminho` e `ProtecaoDados__CertificadosAnteriores__{índice}__Senha`.
- O key ring preserva chaves antigas enquanto dados ainda dependerem delas para descriptografia. O segredo criptografado é mantido enquanto o cadastro estiver `Pendente` e por 24 horas após a transição para estado terminal; o histórico e o verificador permanecem.
- A chave HMAC ativa usa `Seguranca__ImpressaoDigital__VersaoChaveAtiva` e `Seguranca__ImpressaoDigital__ChavesBase64__{versão}`. `ChaveBase64` permanece como compatibilidade legada para a chave `v1`; ela é carregada mesmo após a versão ativa mudar. O registro de idempotência persiste a versão usada, e repetições (inclusive cadastros ainda pendentes) recalculam a impressão digital com essa versão, não com a chave ativa mais recente.
- Na rotação HMAC, provisionar a chave nova e a versão ativa em todas as réplicas sem remover as versões anteriores. Remover uma versão antiga somente após `ExisteCadastroQueDependeDaVersaoImpressao` retornar falso para ela; esse método considera registros dentro da janela idempotente e todos os cadastros pendentes. O procedimento deve ocorrer antes de retirar a chave do Secret/ambiente.

#### Limitação distribuída de requisições

- Os contadores de janelas fixas ficam na tabela MySQL `ContadoresLimiteRequisicoes`, compartilhada por todas as réplicas. A chave de partição é um SHA-256 da política e do IP do cliente; o endereço não é armazenado diretamente.
- Login, cadastro, consulta e operações de refresh/revogação usam os limites configurados em `LimitesRequisicoes`. A decisão de quota não usa memória local; o contador em memória só agenda limpeza periódica de linhas expiradas.
- Se MySQL não puder validar a quota, as rotas limitadas falham fechadas com `503`; readiness também falha quando o banco está indisponível ou há migrations pendentes.
- `X-Forwarded-For` só pode influenciar o IP quando o peer estiver em `Proxies__EnderecosConfiaveis` (IP ou CIDR). Manter `ForwardLimit=1` e simetria dos headers; nunca confiar em encaminhadores enviados por clientes externos.

A consulta deve aplicar limitação de requisições e retornar somente o estado (`Pendente`, `Ativo` ou `RevisãoNecessária`) e informações não sensíveis necessárias para o cliente. Não deve retornar dados de perfil, detalhes técnicos da falha ou informação que permita enumerar identidades. A referência de consulta e o segredo são entregues na resposta do cadastro por HTTPS e não devem ser incluídos em logs.

## 9. Integração HTTP com API de Usuários

A Aplicação define a interface e os contratos da integração. A Infraestrutura implementa o cliente HTTP, configura ponto de acesso e tempo limite, autenticação serviço a serviço, serialização, cancelamento e interpretação técnica das respostas. A API registra essa implementação na composição das dependências.

#### Contrato HTTP aprovado

- Requisição `POST /api/v1/usuarios`.
- O header `Idempotency-Key` contém o identificador estável da operação/evento de caixa de saída; repetições reutilizam exatamente o mesmo valor.
- O corpo contém somente `IdentidadeId`. O modelo atual não define outros campos de perfil e não são enviados identificador de acesso, senha, hash, tokens ou segredos.
- `201 Created` e `200 OK` significam criação ou repetição idempotente bem-sucedida. `400 Bad Request` representa validação e `409 Conflict` representa conflito permanente. `408`, `429`, `5xx`, timeout e falha de conexão são transitórios; `Retry-After` é propagado para a Aplicação. As demais respostas `4xx` são tratadas como falhas permanentes.
- O endereço base é externo por `Usuarios__EnderecoBase`; o timeout por chamada é `Usuarios__TempoLimiteSegundos`, inicialmente 10 segundos. HTTPS é obrigatório fora do ambiente `Development`; HTTP só é aceito com `Usuarios__PermitirHttpLocal=true` e destino loopback. Endereços com credenciais embutidas são rejeitados. O cliente não executa retentativas próprias.

#### Token de serviço e publicação de chaves

A Identidade emite um JWT exclusivo para a comunicação com Usuários, assinado com RS256, validade configurável de até 300 segundos e claim `scope` exatamente igual a `perfis:criar`. `sub` identifica o cliente de serviço. Emissor, audiência e cliente são configurados externamente por `Usuarios__Autenticacao__Emissor`, `Usuarios__Autenticacao__Audiencia` e `Usuarios__Autenticacao__ClienteId`; a duração usa `Usuarios__Autenticacao__DuracaoTokenSegundos`.

A chave privada PEM e o `kid` ativo são fornecidos por `Usuarios__Autenticacao__ChavePrivada__CaminhoArquivo` e `Usuarios__Autenticacao__ChavePrivada__Kid`. A API não carrega nem valida esses arquivos durante a inicialização; lê-os somente quando a integração ou o endpoint JWKS for utilizado. O endpoint público `/.well-known/jwks.json` publica a chave ativa e as chaves públicas anteriores configuradas por pares `Usuarios__Autenticacao__ChavesPublicasAnteriores__{índice}__Kid` e `...__CaminhoArquivo`. Nunca publica componentes privados e responde com `Cache-Control: public, max-age=60`.

O consumidor configura o endereço do JWKS por `Usuarios__Autenticacao__Jwks__Endereco`, atualiza uma vez o documento quando encontra um `kid` desconhecido e rejeita o token se a chave continuar desconhecida. A chave pública anterior permanece publicada até expirarem os tokens correspondentes, mais 60 segundos de tolerância de relógio e até 60 segundos de cache; comprometimento permite remoção emergencial. A API de Usuários não está presente no workspace, portanto o consumo/validação do JWKS e o contrato remoto ainda não foram exercitados ponta a ponta.

A lógica de orquestração e classificação de falhas pertence à Aplicação; o cliente HTTP não deve introduzir retentativas ocultas que excedam as duas tentativas síncronas ou dupliquem as tentativas do caso de uso.

Classificação inicial:

- **Sucesso ou confirmação idempotente:** concluir a caixa de saída e ativar a identidade.
- **Falha transitória:** tempo limite, falha de conexão, `429` ou `5xx`; manter pendente e reagendar.
- **Falha permanente:** erro de validação ou conflito incompatível com o contrato idempotente; mover para `RevisãoNecessária`.
- **Resultado ambíguo**, como tempo limite após possível persistência na API de Usuários: tratar como transitório e repetir a mesma operação idempotente.

O cliente HTTP não registra tokens, chaves, corpos de resposta nem dados pessoais; falhas internas da API de Usuários não são expostas ao consumidor da Identidade.

## 10. Persistência com EF Core e MySQL

A camada Infraestrutura implementa a persistência da Identidade com EF Core e MySQL, mantém seu próprio contexto e migrações e contém as implementações dos Repositórios. A transação inicial da Identidade inclui identidade, registro histórico de idempotência, reserva vigente da chave e mensagem da caixa de saída. A conclusão do processamento deverá atualizar a mensagem e o estado da identidade atomicamente no banco da Identidade.

O esquema inicial contém as tabelas `Identidades`, `RegistrosIdempotenciaCadastro`, `ChavesIdempotenciaAtivas` e `EventosCaixaSaida`. A migration `AdicionarChavesProtecaoDados` acrescenta a tabela dedicada `DataProtectionKeys` para o key ring compartilhado. O histórico de idempotência não é apagado automaticamente; a tabela de chaves vigentes permite liberar e reutilizar uma chave vencida sem apagar o histórico, somente quando uma nova solicitação usa a chave e o cadastro anterior já não está `Pendente`. A cópia protegida do segredo segue a retenção definida na seção 8. O evento guarda identificadores da identidade e da operação, situação, próxima tentativa, contador e campos de concessão para etapas posteriores; nenhum processamento é executado nesta etapa.

A conexão é externa ao código. `appsettings.json` contém somente servidor/porta/banco sem usuário ou senha; o valor completo e credenciais podem ser fornecidos por `ConnectionStrings__Identidade` no ambiente. A fábrica de design-time de migrações exige essa variável de ambiente e não contém conexão padrão com credenciais.

A migration inicial `CriarEsquemaInicial` cria as quatro tabelas próprias do cadastro e suas chaves estrangeiras. A migration `AdicionarChavesProtecaoDados` cria o armazenamento do key ring. A aplicação das migrations é validada nos testes de integração em MySQL 8.4 via Testcontainers.

A API de Usuários mantém seu próprio banco, contexto e migrações. Compartilhar uma instância MySQL não autoriza compartilhar tabelas, conexões lógicas ou consultas entre serviços.

### Provedor aprovado e compatibilidade verificada

O projeto usa o provedor oficial da Oracle, Connector/NET, pelo pacote NuGet `MySql.EntityFrameworkCore` 10.0.12, referenciado pela camada Infraestrutura. O índice do NuGet consultado lista as seguintes versões estáveis compatíveis com .NET 10 e EF Core 10; a versão estável mais recente é **10.0.12**, publicada em 21 de outubro de 2026:

| Pacote | Alvo .NET | Entity Framework Core | Dependência `MySql.Data` | Metadados |
|---|---|---|---|---|
| 10.0.1 | `net10.0` | 10.0.1 | 9.6.0 | [NuGet](https://api.nuget.org/v3-flatcontainer/mysql.entityframeworkcore/10.0.1/mysql.entityframeworkcore.nuspec) |
| 10.0.7 | `net10.0` | 10.0.7 | 9.7.0 | [NuGet](https://api.nuget.org/v3-flatcontainer/mysql.entityframeworkcore/10.0.7/mysql.entityframeworkcore.nuspec) |
| 10.0.9 | `net10.0` | 10.0.9 | 26.7.0 | [NuGet](https://api.nuget.org/v3-flatcontainer/mysql.entityframeworkcore/10.0.9/mysql.entityframeworkcore.nuspec) |
| **10.0.12** | `net10.0` | **10.0.12** | 26.10.0 | [NuGet](https://api.nuget.org/v3-flatcontainer/mysql.entityframeworkcore/10.0.12/mysql.entityframeworkcore.nuspec) |

Versões preliminares não foram consideradas; o índice lista `10.0.0-preview`, `10.0.0-rc` e `11.0.0-preview`, que não foram selecionadas.

A documentação oficial da Oracle indica que Connector/NET 26.10.0 suporta Entity Framework Core 10.0 e .NET 10. A tabela de requisitos do mesmo Connector/NET informa MySQL Server 8.0 ou posterior; esse é o limite mínimo documentado para a versão escolhida, sem especificação de uma versão secundária mais precisa. Não foi identificada incompatibilidade com o alvo do projeto.

Fontes de referência:

- [Suporte a Entity Framework Core no Connector/NET — Oracle](https://docs.oracle.com/cd/E17952_01/connector-net-en/connector-net-entityframework-core.html)
- [Versões e requisitos do Connector/NET — Oracle](https://docs.oracle.com/cd/E17952_01/connector-net-en/connector-net-versions.html)
- [Índice de versões estáveis — NuGet](https://api.nuget.org/v3-flatcontainer/mysql.entityframeworkcore/index.json)
- [Data de publicação da versão 10.0.12 — NuGet](https://api.nuget.org/v3/registration5-gz-semver2/mysql.entityframeworkcore/10.0.12.json)

### Limite de acesso a dados

Somente os Repositórios da Infraestrutura podem executar operações no banco de dados. Os Serviços da Aplicação dependem de interfaces de Repositório; Domínio, API e demais componentes não acessam o banco diretamente. A API referencia a Infraestrutura apenas para composição das dependências.

## 11. Autenticação, credenciais e tokens

- Senhas nunca são armazenadas em texto puro; a Infraestrutura usa `PasswordHasher` do ASP.NET Core Identity, com sal e parâmetros mantidos pela biblioteca, sem criar algoritmos criptográficos próprios. Política inicial aplicada no cadastro: 12 a 128 caracteres, sem exigência de classes específicas de caracteres.
- A autenticação verifica o estado da identidade antes de emitir tokens. Somente `Ativo` pode autenticar.
- Respostas de autenticação não devem revelar se uma conta existe ou está pendente; detalhes ficam apenas em logs seguros.
- O endpoint `POST /api/v1/autenticacao` autentica credenciais; entradas inválidas, senha incorreta, identidade inexistente ou inativa retornam a mesma falha genérica. Limite inicial de cinco tentativas por minuto por IP, compartilhado no MySQL.
- Token de acesso JWT é assinado com RS256, tem validade inicial de **15 minutos**, emissor e audiência configuráveis (`Identidade` e `AplicacaoCadastro` por padrão), `kid` para rotação, `jti`, `iat` e GUID estável da identidade como sujeito. A API valida assinatura RS256, emissor, audiência e expiração, com tolerância inicial de relógio de 60 segundos.
- A chave privada de assinatura é um PEM montado/configurado externamente por `Autenticacao__TokenAcesso__ChavePrivada__CaminhoArquivo`; seu `kid` é `Autenticacao__TokenAcesso__ChavePrivada__Kid`. Chaves públicas anteriores são mantidas pela configuração `Autenticacao__TokenAcesso__ChavesPublicasAnteriores__{índice}__Kid` e `...__CaminhoArquivo`. O endpoint JWKS da Identidade publica essas chaves sem expor material privado.
- Token de renovação é aleatório, tem validade inicial de **7 dias** e somente o SHA-256 é armazenado. `POST /api/v1/autenticacao/renovar` rotaciona o token em transação local; `POST /api/v1/autenticacao/revogar` revoga a família correspondente. Uma reutilização detectada após rotação revoga toda a família.
- Limites iniciais de refresh e revogação: dez operações por minuto por IP, compartilhado no MySQL.
- Reutilização de token de renovação já rotacionado deve ser detectada e acionar a política de revogação da família correspondente.
- Tokens, chaves e credenciais não são registrados em logs nem expostos em mensagens de erro.

## 12. Resultados HTTP e documentação da API

A Aplicação define o resultado da operação. Controladores apenas convertem esse resultado em HTTP, sem reinterpretar as regras.

O cadastro é recebido por `POST /api/v1/cadastros`, com chave de idempotência em `Idempotency-Key`. O estado é consultado por `GET /api/v1/cadastros/{identificadorIdentidade}/status`; o segredo é enviado no header `X-Segredo-Consulta`, nunca na URL. A consulta retorna somente o identificador e o estado. Respostas com identidade inexistente e segredo inválido são indistinguíveis (`404`). Os limites iniciais usam janelas fixas compartilhadas no MySQL e são aplicados entre todas as instâncias.

A autenticação de usuário é `POST /api/v1/autenticacao` e retorna `200` com access token e refresh token; credenciais inválidas, conta inexistente e estado não ativo retornam `401` com mensagem genérica. A renovação é `POST /api/v1/autenticacao/renovar` (`200`) e a revogação da família é `POST /api/v1/autenticacao/revogar` (`204`). Login é limitado a cinco tentativas por minuto por IP; renovação/revogação, dez operações por minuto por IP. As quotas são globais entre réplicas via MySQL.

- **201 (Criado):** identidade e perfil concluídos; estado `Ativo`.
- **202 (Aceito):** identidade persistida, mas fluxo não concluído; o corpo informa explicitamente `Pendente` ou `RevisãoNecessária`.

A documentação OpenAPI/Swagger deve descrever pontos de acesso, parâmetros, objetos de transferência de dados, exemplos, códigos de status e cenários de erro. O ponto de acesso de estado documenta os requisitos do segredo de consulta sem incluir segredos reais nos exemplos.

## 13. Segurança e registro de eventos

- Validar entradas e proteger pontos de acesso contra abuso, força bruta e enumeração.
- Usar HTTPS para comunicação externa e autenticação serviço a serviço para a chamada à Usuários.
- Manter segredos, chaves JWT e chaves de proteção fora do código-fonte.
- Em produção, configurar `AllowedHosts` com hosts específicos. Ao executar atrás de proxy, configurar apenas IPs/CIDRs dos proxies efetivamente confiáveis; headers encaminhados de outros peers não identificam o cliente.
- A autenticação verifica se o hash precisa de atualização conforme as opções atuais do `PasswordHasher`; após senha válida, o novo hash é persistido condicionalmente ao hash anterior para evitar sobrescrever alteração concorrente.
- Não expor rastreamentos de pilha, mensagens internas, senhas, tokens, chaves, segredos de consulta ou dados pessoais desnecessários em respostas ou logs.
- Todos os logs seguem exatamente `[NomeArquivo.NomeMetodo] Mensagem relevante.` e são escritos em português brasileiro.
- Usar níveis Information, Warning, Error e Debug conforme o evento. Exceções devem preservar detalhes técnicos nos logs, sem expô-los ao consumidor. Não registrar dados sensíveis nem em Debug.

## 14. Estratégia de testes

### Testes unitários

- **Domínio:** invariantes, estados e transições válidas; somente `Ativo` pode autenticar.
- **Aplicação:** orquestração de cadastro, padrão de resultados, idempotência, classificação de falhas, limite de tentativas síncronas e atualização de estados.
- Espera progressiva e variação aleatória devem ser testados com relógio e fonte aleatória substituíveis, sem testes dependentes de espera real.

### Testes de integração

- **Infraestrutura:** atomicidade entre identidade, registro de idempotência e caixa de saída; persistência e expiração de concessões temporárias; retomada após reinicialização; controle de concorrência.
- **HTTP com a API de Usuários:** contrato, autenticação serviço a serviço, tempos limite, códigos transitórios/permanentes e repetição idempotente.
- **API:** status `201` e `202`, estado explícito no corpo e autenticação do ponto de acesso de consulta pelo segredo separado.
- Exercitar MySQL ou ambiente equivalente que preserve as garantias transacionais e de concorrência necessárias.

### Cenários de resiliência prioritários

- Usuários indisponível durante as duas tentativas síncronas e posterior recuperação pelo `BackgroundService`.
- Usuários cria perfil, mas a resposta se perde; repetição não cria perfil duplicado.
- Reinício da Identidade durante o processamento e retomada após expiração da concessão temporária.
- Duas ou mais instâncias concorrendo pela mesma mensagem.
- Falha permanente move a identidade para `RevisãoNecessária`, que não autentica e retorna `202` com estado explícito.
- Mesma chave de idempotência repetida em paralelo, repetida com conteúdo diferente ou usada para recuperar a resposta original.
- Segredo de consulta válido/inválido, expiração ou revogação conforme política e proteção contra tentativas excessivas.
- Expiração, rotação e revogação de tokens de acesso e de renovação; detecção de reutilização do token de renovação.

## 15. Containerização e implantação

O Dockerfile da API usa build multi-stage para .NET 10, runtime ASP.NET e usuário não privilegiado. Docker Compose é um perfil local da Identidade com MySQL 8.4 em volume persistente próprio; credenciais, HMAC, certificados e chaves PEM são configurados/montados externamente. A imagem não contém segredos e a API não aplica migrations no startup.

Os manifestos Kubernetes implantam somente a API em duas réplicas, com Service, rolling update, probes, requests/limits e contexto não privilegiado. O MySQL é externo ao Deployment. O key ring Data Protection é persistido no MySQL compartilhado entre as réplicas. Secrets e arquivos privados são provisionados pelo gerenciador de segredos do ambiente e montados somente leitura; nenhum objeto Secret preenchido é versionado.

`/health/live` verifica somente que o processo está executando e não depende do banco, evitando reinícios durante falhas temporárias do MySQL. `/health/ready` consulta pelo Repository a conectividade e se há migrations pendentes, com timeout curto; nunca aplica migrations. A resposta de health não inclui detalhes internos.
