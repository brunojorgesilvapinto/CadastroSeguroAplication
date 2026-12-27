# Decisões Tomadas — Implementação 1 da API de Usuários

> Este registro acompanha a execução de [PLANO_IMPLEMENTACAO_1.md](./PLANO_IMPLEMENTACAO_1.md). As escolhas abaixo resolvem as propostas P1–P9 para permitir a implementação solicitada; as referências pendentes da arquitetura são mantidas para rastreabilidade e a decisão fica explícita aqui. Não altera o contrato nem o código da API de Identidade.

## D001 — Usar `IdentidadeId` como chave primária do perfil

- **Etapa:** 2 — Domínio.
- **Problema:** P1 da arquitetura deixava pendente a chave primária do perfil.
- **Alternativas:** usar `IdentidadeId` como chave primária; ou criar chave `PerfilId` própria e manter `IdentidadeId` como índice único.
- **Decisão adotada:** `IdentidadeId` é a chave primária do perfil.
- **Justificativa:** a primeira versão não tem identidade de perfil independente; reutilizar o identificador que a Identidade gera minimiza colunas e garante um perfil no máximo por identidade. A constraint no MySQL é obrigatória, não basta verificar em memória.
- **Impactos positivos/negativos:** modelo e busca ficam simples; o ciclo de vida do perfil fica acoplado ao identificador da Identidade e futura separação exige migração.
- **Afetados:** entidade do Domínio, mapeamento EF Core, migration, Repository e eventual rota futura.
- **Reversibilidade:** reversível por migration que adicione PerfilId e preserve unicidade de IdentidadeId; exige migração de referências e coordenação de contrato.
- **Referência:** proposta P1, seção 19.B de `ARQUITETURA.md`.

## D002 — Reter registros idempotentes sem expiração automática

- **Etapa:** 4 — Persistência e Infraestrutura.
- **Problema:** P2 não tinha prazo acordado para expiração, e a Outbox pode repetir após atraso ou resposta perdida.
- **Alternativas:** retenção sem expiração; ou prazo bilateral com tombstone/garantia de unicidade que impeça criação tardia duplicada.
- **Decisão adotada:** não apagar nem expirar automaticamente registros idempotentes na primeira versão.
- **Justificativa:** uma repetição antiga deve continuar reconhecida; a unicidade de IdentidadeId também protege a existência de um único perfil.
- **Impactos positivos/negativos:** repetição tardia é segura; tabela cresce continuamente e requer monitoramento. Nenhum dado pessoal adicional é armazenado.
- **Afetados:** entidade/tabela de operações, Repository, migration, métricas e operação.
- **Reversibilidade:** reversível por política coordenada e rotina de retenção; antes de excluir registros, é necessário provar que tombstone e perfil existente continuam evitando duplicidade.
- **Referência:** proposta P2, seção 19.B.

## D003 — Sucesso HTTP sem corpo e sem `Location`

- **Etapa:** 6 — API e contrato HTTP.
- **Problema:** P3 deixava em aberto a representação de sucesso; o cliente atual da Identidade decide pelo status e ignora o corpo.
- **Alternativas:** `201`/`200` sem corpo; ou representação/`Location` acordada bilateralmente.
- **Decisão adotada:** retornar `201 Created` para primeira criação e `200 OK` para repetição idempotente, ambos sem corpo e sem `Location`.
- **Justificativa:** preserva o contrato mínimo consumido pela Identidade e não publica uma rota de consulta que está fora do escopo inicial.
- **Impactos positivos/negativos:** reduz acoplamento e não exige DTO de saída; o cliente não recebe representação/localização do perfil.
- **Afetados:** controller, OpenAPI e testes HTTP. O cliente da Identidade atual permanece compatível.
- **Reversibilidade:** tecnicamente simples, mas adicionar corpo ou `Location` depois requer atualização do contrato e alinhamento bilateral.
- **Referência:** proposta P3, seção 19.B.

## D004 — Confiar na Outbox e no cliente de serviço, sem consulta à Identidade

- **Etapa:** 3/6 — Aplicação e API.
- **Problema:** P4 perguntava se Usuários precisava verificar individualmente a existência de `IdentidadeId`.
- **Alternativas:** confiar na Outbox transacional e JWT autorizado; ou criar prova adicional por endpoint HTTP/declaracão assinada.
- **Decisão adotada:** para a primeira versão, confiar na Outbox transacional da Identidade e no cliente de serviço autenticado/autorizado. Usuários valida formato e unicidade locais, sem consulta HTTP ou banco à Identidade.
- **Justificativa:** identidade e evento são gravados juntos pela Identidade; uma segunda dependência síncrona reduziria disponibilidade e duplicaria responsabilidade. A propriedade do banco continua isolada.
- **Impactos positivos/negativos:** fluxo independente e sem consulta cruzada; Usuários não confirma existência/estado individual por fonte independente e depende da correção e segurança do chamador autorizado.
- **Afetados:** caso de uso e integração HTTP. Não altera a Outbox ou contrato da Identidade.
- **Reversibilidade:** reversível por decisão bilateral e contrato adicional; nunca por acesso direto ao banco alheio.
- **Referência:** proposta P4, seção 19.B.

## D005 — Exigir GUID `D` no header e normalizar o valor

- **Etapa:** 3/6 — Aplicação e API.
- **Problema:** P5 propunha formalizar o formato de `Idempotency-Key`; o emissor atual usa `Guid.ToString("D")`, mas isso não estava formalizado como validação do consumidor.
- **Alternativas:** GUID formato D; ou chave opaca com limites de tamanho definidos bilateralmente.
- **Decisão adotada:** exigir exatamente um header não vazio que passe `Guid.TryParseExact(valor, "D", ...)`, rejeitar `Guid.Empty`, espaços, braces e formato `N`; aceitar dígitos hexadecimais em qualquer caixa e normalizar o GUID para sua forma canônica D antes de persistir/comparar.
- **Justificativa:** formaliza o valor que a Identidade já envia e elimina diferenças de representação para uma mesma chave.
- **Impactos positivos/negativos:** validação e índices previsíveis; futura troca para chaves não GUID exige alteração bilateral. Um erro de formato retorna `400`, que a Identidade trata como permanente.
- **Afetados:** validação de header, contrato OpenAPI, coluna de chave e testes.
- **Reversibilidade:** reversível com evolução bilateral do formato, coluna e validador.
- **Referência:** proposta P5, seção 19.B.

## D006 — Rejeitar propriedades JSON não previstas

- **Etapa:** 6 — API e contrato HTTP.
- **Problema:** P6 deixava em aberto se campos extras seriam rejeitados ou ignorados.
- **Alternativas:** desserialização estrita; ou ignorar campos desconhecidos para tolerância futura.
- **Decisão adotada:** rejeitar propriedades não previstas no JSON v1, incluindo nomes com caixa divergente e duplicatas; corpo válido contém apenas `IdentidadeId`.
- **Justificativa:** o emissor atual é controlado e envia uma propriedade. Falhar cedo torna divergência de contrato visível e evita aceitar dados que aparentam ter efeito.
- **Impactos positivos/negativos:** detecta expansão não negociada; emissor que envie campo extra recebe `400`, classificado como permanente pela Identidade.
- **Afetados:** opções de serialização MVC, DTO de requisição, OpenAPI e testes.
- **Reversibilidade:** reversível mudando a política serializadora e os testes; extensão do contrato deve ser versionada/coordenada.
- **Referência:** proposta P6, seção 19.B.

## D007 — Reutilizar o provedor Oracle Connector/NET

- **Etapa:** 4 — Persistência e Infraestrutura.
- **Problema:** P7 exigia escolha de provedor compatível com .NET/EF Core 10.
- **Alternativas:** Oracle Connector/NET usado na Identidade; outro provedor compatível após avaliação.
- **Decisão adotada:** usar `MySql.EntityFrameworkCore` 10.0.12 e `Microsoft.EntityFrameworkCore.Design` 10.0.12; testes MySQL usam `Testcontainers.MySql` 4.17.0, conforme versões já usadas na Identidade. Isso não cria referência entre projetos.
- **Justificativa:** compatibilidade registrada na arquitetura da Identidade, EF Core 10 e alinhamento do provedor oficial; a solução e o banco de Usuários permanecem independentes.
- **Impactos positivos/negativos:** reduz diferenças de provedor e aproveita testes de integração já conhecidos; versões/propriedades ainda precisam ser verificadas em migrations e concorrência de Usuários.
- **Afetados:** arquivos de projeto de Infraestrutura/testes e migration.
- **Reversibilidade:** reversível por troca de provedor e recriação/verificação de migrations; pode exigir migração de schema.
- **Referência:** proposta P7, seção 19.B; versões verificadas nos `.csproj` da Identidade.

## D008 — Respeitar `max-age=60`, sem usar cache vencido

- **Etapa:** 5 — Autenticação de serviço JWT e JWKS.
- **Problema:** P8 perguntava se chave cacheada poderia continuar sendo usada após a validade publicada pelo JWKS.
- **Alternativas:** respeitar `max-age` sem extensão; ou permitir janela limitada de cache vencido com política de comprometimento.
- **Decisão adotada:** usar chave em cache somente enquanto estiver dentro do prazo de 60 segundos. Após expiração, atualizar JWKS antes de confiar na chave; sem resposta válida e chave utilizável, falhar fechada com `503` e `Retry-After: 5` segundos como intervalo configurado para repetição.
- **Justificativa:** segue o cabeçalho real publicado pela Identidade e evita aceitar indefinidamente uma chave removida.
- **Impactos positivos/negativos:** limita aceitação de chaves retiradas; indisponibilidade JWKS maior que o cache pode suspender temporariamente a chamada de criação. A Identidade atual trata `503` como transitório.
- **Afetados:** opções JWKS, serviço de consulta/cache, manipulador de autenticação e testes de rotação/indisponibilidade.
- **Reversibilidade:** reversível por adoção de cache vencido com limite explícito e novos testes; ampliação exige avaliar remoção emergencial.
- **Referência:** proposta P8, seção 19.B.

## D009 — Persistir perfil e idempotência atomicamente

- **Etapa:** 3/4 — Aplicação e Persistência.
- **Problema:** P9 deixava a garantia de concorrência/idempotência persistente sem mecanismo aprovado.
- **Alternativas:** transação local com restrição única persistente da chave; ou protocolo multi-transação com estado pendente e recuperação distribuída.
- **Decisão adotada:** gravar perfil e registro idempotente na mesma transação MySQL; chave de operação única e `IdentidadeId` único no banco; após violação concorrente, reler a operação e o perfil confirmados e mapear `200` somente para repetição equivalente, caso contrário `409`.
- **Justificativa:** torna perfil/resultado indivisíveis após falha e protege concorrência entre processos/réplicas com garantias do banco, não memória local.
- **Impactos positivos/negativos:** fluxo simples e seguro contra resposta perdida; transação e tratamento de conflito dependem da semântica do provedor MySQL selecionado.
- **Afetados:** Repository, entidades/mapeamentos, migration, serviço de Aplicação e testes de concorrência.
- **Reversibilidade:** possível por protocolo multi-transação futuro, mas exige novos estados, recuperação e migração; não remover restrições sem prova de segurança equivalente.
- **Referência:** proposta P9, seção 19.B.

## D010 — Usar Controllers MVC e OpenAPI integrado

- **Etapa:** 1/6 — Estrutura e API HTTP.
- **Problema:** a solução Usuários não tinha padrão de endpoints implementado.
- **Alternativas:** Minimal APIs; Controllers MVC.
- **Decisão adotada:** Controllers MVC com `[ApiController]`, pois a arquitetura/contexto do projeto exige camada de Controllers que delega a Services. Usar OpenAPI integrado do ASP.NET Core 10, sem Swashbuckle, e arquivo `.http` para teste manual.
- **Justificativa:** segue a arquitetura aprovada e evita misturar estilos. A API da Identidade já usa Controllers e `AddOpenApi`.
- **Impactos positivos/negativos:** consistente com o restante do sistema e metadata de controller; mais cerimônia que Minimal APIs para uma única rota.
- **Afetados:** projeto API, inicialização, controller, OpenAPI e `Usuarios.http`.
- **Reversibilidade:** possível migrar estilo, mas exige reescrita de endpoint e revisão OpenAPI/testes.

## D011 — Respostas de erro e cancelamento

- **Etapa:** 3/6 — Aplicação e API.
- **Problema:** garantir erros claros sem vazar detalhes nem divergir dos status que o cliente da Identidade interpreta.
- **Alternativas:** erros específicos por controller; Problem Details integrado e resultados tipados da Aplicação.
- **Decisão adotada:** Services retornam `Sucesso`/`Valor`/`Erros`, têm `try/catch` com registro seguro; controllers traduzem apenas categorias/resultados para status. Usar `AddProblemDetails`, `UseExceptionHandler` e `UseStatusCodePages` para falhas HTTP; não incluir detalhes internos. Propagar cancelamento do cliente.
- **Justificativa:** segue `CONTEXTO_PROJETO.md` e a API da Identidade, mantendo comportamento previsível.
- **Impactos positivos/negativos:** erros padronizados e sem exposição interna; serviços precisam classificar corretamente validação/conflito/infraestrutura.
- **Afetados:** resultado da Aplicação, serviços, inicialização, controller e testes.
- **Reversibilidade:** fácil trocar detalhes de formato, mas status consumidos pela Identidade exigem mudança bilateral.

## D012 — Tipos e schema MySQL

- **Etapa:** 2/4 — Domínio e persistência.
- **Problema:** definir representação persistida de GUID e tabelas sem acrescentar dados cadastrais.
- **Alternativas:** GUID `char(36)` alinhado à Identidade; `BINARY(16)` compacto com conversão específica do provedor.
- **Decisão adotada:** usar GUIDs do CLR mapeados explicitamente a `char(36)`, forma já usada pelos GUIDs da Identidade e compatível com o provedor selecionado; persistir somente `IdentidadeId` no perfil e chave de operação + `IdentidadeId` na operação.
- **Justificativa:** legibilidade operacional e alinhamento com o schema/provedor existente; normalização de Idempotency-Key é D005.
- **Impactos positivos/negativos:** debugging e compatibilidade simples; ocupa mais espaço que BINARY(16), sem impacto material esperado na escala inicial.
- **Afetados:** configuração EF Core, migrations e testes MySQL.
- **Reversibilidade:** possível por migration/conversão; todos os índices/FKs precisam ser migrados coordenadamente.

## D013 — Readiness pelo Repository, com verificação de schema

- **Etapa:** 7 — Segurança operacional e verificações de saúde.
- **Problema:** confirmar conectividade/schema sem permitir que API/Aplicação acessem `DbContext`.
- **Alternativas:** health check acessando DbContext na API; abstração de disponibilidade na Aplicação implementada por Repository; apenas teste de conectividade.
- **Decisão adotada:** seguir o padrão da Identidade: health check da API chama a abstração de disponibilidade; Repository da Infraestrutura verifica conexão, migrations pendentes e existência das tabelas/colunas essenciais. Toda consulta de metadados fica dentro do Repository. Liveness verifica apenas o processo; readiness não depende de JWKS.
- **Justificativa:** mantém todas as operações DB na Infraestrutura e cobre a lacuna conhecida de `GetPendingMigrationsAsync` não detectar tabela removida manualmente se o histórico continuar marcado.
- **Impactos positivos/negativos:** respeita Clean Architecture e detecta schema corrompido; verificação por metadados é específica ao provedor MySQL e tem custo de consulta.
- **Afetados:** contrato de disponibilidade, Repository, health check, mapeamento do schema e testes.
- **Reversibilidade:** a implementação pode ser simplificada após evidência, sem mudar regra de que readiness confirma schema.

## D014 — Timeout JWKS e `Retry-After`

- **Etapa:** 5 — Autenticação de serviço JWT e JWKS.
- **Problema:** chamada JWKS precisa de limite e falha transitória precisa orientar a Identidade.
- **Alternativas:** timeout ilimitado; timeout fixo; timeout configurável com valor padrão.
- **Decisão adotada:** timeout de consulta de 5 segundos, configurável externamente; indisponibilidade sem chave confiável retorna `503` e `Retry-After: 5`. Não repetir automaticamente a chamada JWKS além da atualização única em caso de `kid` desconhecido.
- **Justificativa:** evita manter requisição pendurada e dá tempo explícito à Outbox para reagendar; a Identidade já consome `Retry-After` e classifica `5xx` como transitório.
- **Impactos positivos/negativos:** limite previsível e recuperação guiada; falha prolongada ainda requer observabilidade/operação da Identidade.
- **Afetados:** opções/cliente HTTP JWKS, manipulador de autenticação e testes.
- **Reversibilidade:** timeout e intervalo são configurações externas; atualizar em runtime não muda schema nem contrato.

## D015 — Provedor e dependências de teste

- **Etapa:** 1/4/12 — Estrutura, persistência e auditoria.
- **Problema:** fixar versões compatíveis e reproduzíveis.
- **Alternativas:** pacotes/versões já utilizados na Identidade; versões diferentes depois de avaliação.
- **Decisão adotada:** usar versões observadas nos projetos existentes: `Microsoft.AspNetCore.OpenApi` e abstrações Microsoft.Extensions 10.0.16; `Microsoft.Bcl.Cryptography` 10.0.16 (pin para corrigir dependência transitiva, ver D022/D032); `System.IdentityModel.Tokens.Jwt` 8.25.0; `Microsoft.EntityFrameworkCore.Design` 10.0.12; `MySql.EntityFrameworkCore` 10.0.12; testes com `Testcontainers.MySql` 4.17.0, xUnit 2.9.3, runner 3.1.4, Coverlet 6.0.4 e Microsoft.NET.Test.Sdk 17.14.1. A API usa `AuthenticationHandler` do framework, não o pacote JwtBearer.
- **Justificativa:** compatibilidade com .NET 10/EF Core 10 e versões já usadas e testadas no workspace.
- **Impactos positivos/negativos:** alinhamento e reuso de experiência; versões precisam de auditoria NuGet antes do release e atualização coordenada.
- **Afetados:** arquivos `.csproj`, restore e auditoria de dependências.
- **Reversibilidade:** reversível por atualização dos pacotes após testes de compatibilidade.

## D016 — Configuração externa e segredos

- **Etapa:** 1/5/9/10 — Estrutura, autenticação, Docker e Kubernetes.
- **Problema:** valores de confiança e chaves não foram fornecidos e não podem ser inventados.
- **Alternativas:** valores embutidos/locais; configuração externa obrigatória e segredos gerenciados pelo ambiente.
- **Decisão adotada:** emissor, audiência, cliente autorizado, endereço JWKS, timeout, connection string, `AllowedHosts` e proxies confiáveis são externos; chaves privadas/segredos não são exigidos nem armazenados por Usuários. Testes usam material efêmero gerado em runtime.
- **Justificativa:** mantém configuração por ambiente e impede segredos versionados; a API de Usuários apenas consulta chaves públicas JWKS.
- **Impactos positivos/negativos:** implantação segura e independente; configurações ausentes impedem chamadas protegidas e precisam de provisionamento antes da readiness de uso.
- **Afetados:** opções, Compose, manifestos e pipeline de deploy.
- **Reversibilidade:** nomes de configuração podem ser versionados, mas mudança requer atualizar ambiente/manifestos.

## D017 — Testes HTTP manuais e concorrência real

- **Etapa:** 1/6/11/12 — Estrutura, API, integração e auditoria.
- **Problema:** manter contrato inspecionável e verificar garantias que mocks não demonstram.
- **Alternativas:** apenas mocks; testes de unidade + MySQL real/Testcontainers + arquivo `.http`.
- **Decisão adotada:** manter testes unitários e de API isolados, usar MySQL real por Testcontainers para migrations/atomicidade/concorrência e criar `codigo-fonte/Usuarios.API/Usuarios.http` sem segredo real para chamada manual.
- **Justificativa:** único modo confiável de provar índices, transação e concorrência reais, além de facilitar reprodução manual do endpoint.
- **Impactos positivos/negativos:** maior confiança; exige Docker disponível para testes de integração e exige documentar bloqueio ambiental caso não esteja.
- **Afetados:** projetos de teste, `codigo-fonte/Usuarios.API/Usuarios.http` e validação final.
- **Reversibilidade:** testes podem ser ajustados sem alterar contrato; não substituir testes MySQL por banco em memória para concorrência.

## D018 — Contrato de resultado e casos de uso da Aplicação

- **Etapa:** 3 — Contratos e camada de Aplicação.
- **Problema:** definir como a Aplicação distingue perfil criado, repetição idempotente, conflito de negócio, validação e falha de dependência.
- **Alternativas:** retornar tipos HTTP/`IActionResult` da Aplicação; lançar exceções para regras esperadas; ou usar resultado funcional independente de transporte.
- **Decisão adotada:** usar resultado com `Sucesso`, `Valor` e `Erros`, erros categorizados em português e valor de sucesso que distingue criação de repetição. O Repository retorna estados de persistência para criado/repetido/conflito/falha transitória; exceções inesperadas são registradas e viram erro interno seguro.
- **Justificativa:** segue padrão explícito do projeto e permite testar Aplicação sem API/HTTP. Regras de mapeamento de status permanecem no controller.
- **Impactos positivos/negativos:** resultados claros e testáveis; exige manter categorias coerentes nos mapeamentos de API.
- **Afetados:** contratos/DTOs de Aplicação, serviço de criação, interfaces de Repository, controller e testes.
- **Reversibilidade:** reversível por adaptação de resultados e consumidores; alteração pode afetar todos os mapeamentos HTTP/testes.

## D019 — Validar GUID e normalizar chave antes do Repository

- **Etapa:** 3 — Contratos e camada de Aplicação.
- **Problema:** o consumidor precisa aplicar P5 sem depender de validação superficial no header/controller.
- **Alternativas:** validar só no controller; parsear chave na API e passar Guid; ou passar valor textual e validar regra no caso de uso.
- **Decisão adotada:** DTO de Aplicação recebe `IdentidadeId` e texto do header; serviço verifica exatamente formato D, não vazio/sem espaços/chaves/N, aceita caixa hexadecimais e converte para Guid canônico antes do Repository. Também rejeita `Guid.Empty`.
- **Justificativa:** regra fica testável no caso de uso e chamadas alternativas não contornam a validação; controller continua apenas fazendo binding e mapeando resultado.
- **Impactos positivos/negativos:** uma única regra de validação e armazenamento `char(36)` GUID estável; validação incorreta retorna 400 permanente no cliente atual da Identidade.
- **Afetados:** solicitação de Aplicação, serviço, Repository, controller e testes para casos de formato.
- **Reversibilidade:** reversível com D005 após coordenação bilateral e migration do armazenamento se necessário.

## D020 — Registro de eventos por abstração da Aplicação

- **Etapa:** 3 — Contratos e camada de Aplicação.
- **Problema:** Services devem registrar exceções no formato de log do projeto sem depender de controllers ou expor dependência ASP.NET ao Domínio.
- **Alternativas:** usar `ILogger` diretamente em Application; não registrar; ou usar abstração do projeto implementada em Infraestrutura.
- **Decisão adotada:** definir `IRegistroEventos` em Aplicação e implementar em Infraestrutura com logging estruturado e prefixo `[NomeArquivo.NomeMetodo]`.
- **Justificativa:** a Identidade já segue esse padrão; mantém dependência externa fora do Domínio e permite teste com registrador falso.
- **Impactos positivos/negativos:** coerência e testabilidade; cria uma abstração adicional, mas restrita à necessidade de log das Services.
- **Afetados:** contracts de Aplicação, Services, registro DI, implementação Infrastructure e testes.
- **Reversibilidade:** reversível trocando implementação/adaptador; nomes e eventos precisam preservar formato obrigatório.

## D021 — Versões de pacotes de integração e teste

- **Etapa:** 4/5/11 — Persistência, autenticação e testes integrados.
- **Problema:** a solução nova precisa de dependências explícitas para EF/MySQL, HTTP/JWT, OpenAPI e testes executáveis em CI/local.
- **Alternativas:** escolher versões independentes de cada projeto; ou reutilizar versões estáveis já usadas pela Identidade para dependências compartilhadas por ecossistema, sem compartilhar assemblies de aplicação.
- **Decisão adotada:** usar o Oracle Connector/NET `MySql.EntityFrameworkCore` 10.0.12 e EF Core Design 10.0.12; ASP.NET Core OpenAPI, MVC Testing e abstrações Microsoft.Extensions em 10.0.16; `System.IdentityModel.Tokens.Jwt` 8.25.0; xUnit 2.9.3, Test SDK 17.14.1, runner 3.1.4, Coverlet 6.0.4 e Testcontainers.MySql 4.17.0, conforme referências existentes no workspace. A autenticação usa `AuthenticationHandler` do framework, não o pacote JwtBearer (D032). A seleção será validada por restore/build/teste e auditoria NuGet.
- **Justificativa:** compatibilidade com .NET 10/EF Core 10 e consistência com versões verificadas na Identidade, preservando soluções e registros de dependências independentes.
- **Impactos positivos/negativos:** reduz diferenças de execução e reaproveita versões conhecidas; exige rever versão se incompatibilidade ou vulnerabilidade for encontrada, registrando nova decisão.
- **Afetados:** arquivos `.csproj`, restore, testes de infraestrutura/API e auditoria de dependências.
- **Reversibilidade:** reversível por atualização explícita de versões e regressão completa; mudança do provedor pode exigir migration/ajuste do schema.

## D022 — Corrigir dependência transitiva vulnerável do JWT

- **Etapa:** 5 — Autenticação de serviço JWT e JWKS.
- **Problema:** restore/listagem de pacotes detectou `Microsoft.Bcl.Cryptography` 10.0.2 como vulnerabilidade High `GHSA-jhxf-6qff-p2jg`, transitiva no grafo IdentityModel/JWT em `Usuarios.API` e `Usuarios.API.Testes`.
- **Alternativas:** manter a versão vulnerável; remover autenticação/JWT; ou fixar diretamente uma versão corrigida compatível já usada no projeto Identity.
- **Decisão adotada:** adicionar referência direta a `Microsoft.Bcl.Cryptography` 10.0.16 em `Usuarios.API`, versão que já é usada por `Identidade.Infraestrutura`, para substituir a versão transitiva 10.0.2. Validar que restore e testes resolvam 10.0.16 e que NU1903 desapareça.
- **Justificativa:** preservar JWT RS256 exigido pelo contrato e evitar manter a vulnerabilidade quando há versão corrigida compatível observada no workspace.
- **Impactos positivos/negativos:** elimina a resolução vulnerável se a versão 10.0.16 corrigir o aviso; cria pin direto de dependência transitiva que deve ser revisto quando o grafo pai passar a exigir versão segura por padrão.
- **Afetados:** `Usuarios.API.csproj`, restore da API/testes e relatório de dependências.
- **Reversibilidade:** remover o pin somente após confirmar que todas as dependências transitivas resolvem versão não vulnerável; repetir auditoria e build.
- **Referência:** aviso NU1903 do NuGet, que reportou severidade alta para 10.0.2.

## D023 — Fixar ferramenta local de migrations

- **Etapa:** 4 — Persistência e Infraestrutura.
- **Problema:** a máquina tem `dotnet-ef` global 10.0.16, enquanto a arquitetura de referência da Identidade usa ferramentas EF 10.0.12 e o provedor/Design de Usuários foram fixados em 10.0.12.
- **Alternativas:** depender da ferramenta global instalada por máquina; usar a global 10.0.16; ou fixar `dotnet-ef` localmente na versão 10.0.12.
- **Decisão adotada:** criar manifesto local de ferramenta e fixar `dotnet-ef` 10.0.12 para comandos de migrations de Usuários.
- **Justificativa:** torna a geração/aplicação de migrations reproduzível entre desenvolvedores e alinha ferramenta, EF Design e provedor utilizados.
- **Impactos positivos/negativos:** reduz diferenças de tooling; exige executar `dotnet tool restore` e atualizar o manifesto em upgrade coordenado.
- **Afetados:** `Usuarios/dotnet-tools.json`, comandos de build/migration e documentação local.
- **Reversibilidade:** atualizar/remover a ferramenta local e rever migrations; nenhum schema já aplicado é alterado por instalar a ferramenta.

## D024 — Cache JWKS local por processo

- **Etapa:** 5 — Autenticação de serviço JWT e JWKS.
- **Problema:** aplicar D008 sem introduzir cache distribuído ou dependência adicional.
- **Alternativas:** cache local no serviço singleton; `IMemoryCache` como pacote separado; ou cache distribuído/compartilhado.
- **Decisão adotada:** manter o último documento JWKS e sua expiração `max-age` em memória no serviço singleton, com `SemaphoreSlim` para serializar atualizações concorrentes. Réplicas consultam o endpoint e mantêm caches próprios; cada cache expira em até 60 segundos.
- **Justificativa:** chaves são públicas e o cache é descartável; não há necessidade de persistência/distribuição entre pods, e a solução usa apenas mecanismos já disponíveis.
- **Impactos positivos/negativos:** elimina dependência de cache distribuído e falha do cache permite buscar novamente; réplicas podem observar uma rotação em instantes diferentes, limitada pelo TTL e pela atualização forçada de `kid` desconhecido.
- **Afetados:** serviço JWKS da Infraestrutura, registro DI e testes de concorrência/cache.
- **Reversibilidade:** fácil migrar para outro cache sem alterar o contrato; manter o fail-closed e os limites de validade.

## D025 — Manipulador de autenticação de serviço

- **Etapa:** 5 — Autenticação de serviço JWT e JWKS.
- **Problema:** distinguir token inválido (`401`), falta de autorização (`403`) e ausência temporária de chave JWKS (`503`), além de forçar uma atualização em `kid` desconhecido.
- **Alternativas:** JwtBearer com gerenciador de configuração/handlers personalizados; manipulador de autenticação próprio com validação IdentityModel explícita.
- **Decisão adotada:** usar `AuthenticationHandler` próprio, com `JwtSecurityTokenHandler`/`TokenValidationParameters` para validação e serviço JWKS da Infraestrutura para obtenção/cache. A falha temporária do JWKS é transportada ao desafio HTTP como `503`; validação real falha em `401`; autorização da política controla `403`.
- **Justificativa:** separa explicitamente falhas de dependência das rejeições do token, sem permitir aceitação permissiva e com uma atualização assíncrona de JWKS controlada.
- **Impactos positivos/negativos:** status e ciclo de atualização ficam determinísticos; aumenta código de autenticação próprio e exige testes completos de claims/algoritmo/chaves.
- **Afetados:** configuração de autenticação, manipulador API, política de autorização, serviço JWKS e testes.
- **Reversibilidade:** possível migrar para JwtBearer se um gerenciador de configuração preservar a mesma semântica HTTP e os mesmos testes.

## D026 — Nomes e externalização das configurações

- **Etapa:** 1/5/7/9/10 — Estrutura, segurança e implantação.
- **Problema:** fornecer chaves de configuração para host, banco, JWT/JWKS e saúde sem inventar valores de emissor, audiência, cliente ou URLs.
- **Alternativas:** valores codificados; nomes de ambiente próprios e consistentes com .NET; reutilizar nomes da Identidade, que configuram o emissor, não o consumidor.
- **Decisão adotada:** usar `ConnectionStrings__Usuarios`, `AutenticacaoServico__Emissor`, `AutenticacaoServico__Audiencia`, `AutenticacaoServico__ClienteId`, `AutenticacaoServico__EnderecoJwks`, `AutenticacaoServico__TempoLimiteJwksSegundos`, `AllowedHosts`, `Proxies__EnderecosConfiaveis` e `VerificacoesSaude__TempoLimiteSegundos`. Emissor/audiência/cliente/endereço são obrigatórios e externos; timeout JWKS padrão é 5 segundos e timeout de readiness padrão é 3 segundos, ambos validáveis/configuráveis.
- **Justificativa:** não confunde configuração de emissão da Identidade com configuração de validação de Usuários e não fixa valores específicos de ambiente.
- **Impactos positivos/negativos:** mapeamento explícito para ConfigMap/Secrets; os nomes passam a ser parte operacional e mudanças futuras precisam atualizar implantação/documentação.
- **Afetados:** opções/configuração API/Infraestrutura, `appsettings` sem segredos, Compose e manifestos.
- **Reversibilidade:** chaves podem manter alias temporário numa migração de configuração, sem afetar contrato HTTP.

## D027 — Validação de schema pela prontidão no Repository

- **Etapa:** 7 — Segurança operacional.
- **Problema:** `CanConnectAsync` e histórico de migrations não detectam, sozinhos, tabela/coluna removida manualmente após migration aplicada.
- **Alternativas:** confiar somente no histórico EF; usar health check com `DbContext` na API; ou consultar metadados essenciais dentro do Repository.
- **Decisão adotada:** o Repository verifica conexão e migrations pendentes e consulta somente metadados em `information_schema` para confirmar as duas tabelas, três colunas GUID `char(36)`, as chaves primárias exatas de perfil/operação e a FK interna da operação ao perfil. A API chama a abstração definida na Aplicação; nenhum `DbContext`/SQL sai da Infraestrutura.
- **Justificativa:** satisfaz a readiness exigida e preserva o limite de acesso ao banco.
- **Impactos positivos/negativos:** detecta schema ausente/incompatível; a consulta de metadados é específica a MySQL e deve ser atualizada junto a migrations.
- **Afetados:** Repository de disponibilidade, nomes de tabelas/colunas da migration, HealthCheck e testes MySQL.
- **Reversibilidade:** pode ser substituída por verificador equivalente contido no Repository, sem relaxar a propriedade do acesso.

## D028 — Nível de isolamento da transação de criação

- **Etapa:** 4 — Persistência e Infraestrutura.
- **Problema:** concorrência de criação pode ocorrer em múltiplas requisições/processos; é preciso definir o nível de isolamento sem depender de locks em memória.
- **Alternativas:** usar isolamento padrão do provedor; explicitar `ReadCommitted`; ou usar isolamento mais restritivo e depender de bloqueios de leitura.
- **Decisão adotada:** abrir transação local com `IsolationLevel.ReadCommitted`, seguindo o padrão dos repositórios transacionais da Identidade, e usar constraints únicas do banco como garantia de serialização das chaves/perfis.
- **Justificativa:** torna explícito o comportamento esperado e evita elevar isolamento sem necessidade; as constraints continuam sendo a barreira final contra corridas.
- **Impactos positivos/negativos:** comportamento testável e alinhado ao serviço existente; depende de MySQL/InnoDB e exige validar concorrência real com Testcontainers.
- **Afetados:** Repository, migration/índices e testes de persistência concorrente.
- **Reversibilidade:** configuração pode ser alterada depois de testes de carga/concorrência, sem alterar o contrato, mas precisa nova regressão MySQL.

## D029 — Projeto de inicialização da ferramenta EF

- **Etapa:** 4 — Persistência e Infraestrutura.
- **Problema:** `dotnet ef` com API como projeto de inicialização exigiu `Microsoft.EntityFrameworkCore.Design` na API, o que ampliaria uma dependência de desenvolvimento fora da Infraestrutura.
- **Alternativas:** adicionar EF Design como dependência privada à API; ou usar a fábrica de contexto da Infraestrutura como projeto de inicialização da ferramenta.
- **Decisão adotada:** executar `dotnet ef` com `Usuarios.Infraestrutura` como projeto-alvo e de inicialização; a fábrica usa somente `ConnectionStrings__Usuarios` externa. Não adicionar EF Design à API.
- **Justificativa:** mantém ferramentas de migrations e conhecimento do provedor na camada de Infraestrutura e preserva a direção de dependências.
- **Impactos positivos/negativos:** a API não recebe pacote de design; comandos de migration precisam indicar o projeto Infrastructure e exigir a variável de ambiente.
- **Afetados:** `FabricaContextoUsuarios`, manifesto `dotnet-tools.json`, comandos/CI e documentação operacional.
- **Reversibilidade:** é possível adicionar pacote de design privado à API se surgir razão técnica, mas deve ser registrado e mantido fora de runtime.

## D030 — Transporte JWKS, tolerância de relógio e proxies

- **Etapa:** 5/7/10 — Autenticação, segurança operacional e implantação.
- **Problema:** exigir transporte seguro para chaves públicas, tolerância de relógio coerente com o serviço emissor e confiança explícita em proxies.
- **Alternativas:** aceitar HTTP em qualquer ambiente; permitir somente HTTPS remoto e opt-in loopback em Development; usar tolerância fixa ou externa; confiar em todos os forwarded headers ou em lista de proxies.
- **Decisão adotada:** JWKS usa HTTPS fora de Development; HTTP só é permitido em Development para loopback com `PermitirHttpLocal` explícito. O cliente JWKS não segue redirecionamentos nem envia cookies. Tolerância JWT padrão é 60 segundos, configurável. `AllowedHosts` de produção é obrigatório/específico. `X-Forwarded-*` só é aceito de IP/CIDR confiável, `ForwardLimit=1` e headers simétricos.
- **Justificativa:** alinha-se à política de transporte da integração da Identidade, à tolerância usada nos tokens atuais e evita confiar em headers controlados por clientes.
- **Impactos positivos/negativos:** reduz risco de interceptação/spoofing e mantém compatibilidade com Development; exige provisionar HTTPS, allowlist de host e lista correta de proxies em cada ambiente.
- **Afetados:** configuração de API/JWKS, middleware de forwarded headers, launch settings, Compose e Deployment.
- **Reversibilidade:** alterar allowlists/hosts e tolerância é configurável; relaxar HTTPS ou proxies exige nova avaliação de segurança.

## D031 — Exigir `iat` e limitar vida do token de serviço

- **Etapa:** 5 — Autenticação de serviço JWT e JWKS.
- **Problema:** a validade máxima de 300 segundos é definida para o token emitido pela Identidade; validar somente `exp`/`nbf` não limita a vida total se um emissor assinar um token de duração maior.
- **Alternativas:** confiar apenas na validação temporal padrão; ou validar `iat` e exigir `exp - iat` de no máximo 300 segundos.
- **Decisão adotada:** além de assinatura, `iss`, `aud`, `exp`, `nbf`, `kid`, escopo e cliente, exigir `iat` numérico e rejeitar token cujo intervalo `exp - iat` não esteja entre zero e 300 segundos; tolerar `iat` futuro somente dentro da tolerância de relógio D030.
- **Justificativa:** aplica localmente o limite definido pelo emissor e impede aceitar token válido por período maior que o contrato de serviço.
- **Impactos positivos/negativos:** limite de vida verificável pelo consumidor; tokens de serviço sem `iat` ou com janela maior serão rejeitados e, conforme o chamador atual, poderão levar a `RevisãoNecessária`.
- **Afetados:** manipulador JWT, testes de autenticação e compatibilidade com emissor da Identidade.
- **Reversibilidade:** relaxar exige contrato bilateral; não deve ser removido apenas para aceitar um token malformado.

## D032 — Remover o pacote JwtBearer redundante e o pin transitivo

- **Etapa:** 5 — Autenticação de serviço JWT e JWKS.
- **Problema:** a implementação D025 usa `AuthenticationHandler` do framework para distinguir erro de JWT de indisponibilidade JWKS; o pacote `Microsoft.AspNetCore.Authentication.JwtBearer` não é usado diretamente e seu restore introduziu a dependência transitiva vulnerável `Microsoft.Bcl.Cryptography` 10.0.2.
- **Alternativas:** manter JwtBearer e fixar Bcl.Cryptography 10.0.16 (D022); ou remover JwtBearer não utilizado e manter a validação com `System.IdentityModel.Tokens.Jwt` e as abstrações Authentication já fornecidas pelo ASP.NET Core.
- **Decisão adotada:** remover `Microsoft.AspNetCore.Authentication.JwtBearer`, não usado pelo manipulador próprio; manter o pin direto `Microsoft.Bcl.Cryptography` 10.0.16 de D022 porque restore posterior confirmou que a dependência IdentityModel/JWT ainda resolve 10.0.2 sem o pin.
- **Justificativa:** reduz dependência sem uso e mantém a versão corrigida necessária à árvore IdentityModel que suporta a validação JWT.
- **Impactos positivos/negativos:** remove o pacote JwtBearer não utilizado e mantém um pin explícito de correção até que a dependência transitiva seja atualizada; a validação JWT própria continua exigindo testes de segurança.
- **Afetados:** `Usuarios.API.csproj`, restore/auditoria e testes de autenticação.
- **Reversibilidade:** remover o pin somente quando o restore mostrar versão corrigida sem override; reintroduzir JwtBearer exige nova avaliação do grafo e da classificação 401/403/503.

## D033 — Testar o manipulador interno sem expô-lo como API pública

- **Etapa:** 5 — Autenticação de serviço JWT e JWKS.
- **Problema:** a validação JWT precisa de testes de integração de claims/status, mas o manipulador é detalhe interno da API e o projeto não deve expor endpoints diagnósticos de produção.
- **Alternativas:** tornar manipulador/opções públicos; testar somente por chamadas do endpoint de negócio depois da Etapa 6; ou conceder `InternalsVisibleTo` apenas ao assembly de testes e montar um pipeline TestServer de teste.
- **Decisão adotada:** manter os tipos de segurança internos e conceder visibilidade interna somente a `Usuarios.API.Testes`; os testes criam endpoint protegido efêmero no TestServer, sem adicionar rota diagnóstica ao produto.
- **Justificativa:** testa o comportamento real do esquema/autorização antes do endpoint final sem ampliar a superfície pública nem enfraquecer segurança.
- **Impactos positivos/negativos:** cobertura isolada de `401`/`403`/`503`; adiciona atributo de assembly de teste e código auxiliar no projeto de testes.
- **Afetados:** `Usuarios.API/Properties/AssemblyInfo.cs` e testes de autenticação da API.
- **Reversibilidade:** remover visibilidade interna após mover cobertura para testes de endpoint completo; nenhum contrato HTTP de produção muda.

## D034 — Correlação HTTP e métricas de baixo risco

- **Etapa:** 8 — Logs e observabilidade.
- **Problema:** associar logs de uma chamada distribuída e obter contadores/latência sem registrar identificadores ou payload sensível.
- **Alternativas:** aceitar ID arbitrário de correlação enviado pelo cliente; adicionar biblioteca de telemetria; ou usar `Activity.TraceId`/`HttpContext.TraceIdentifier` e métricas BCL (`System.Diagnostics.Metrics`).
- **Decisão adotada:** adicionar middleware que usa `Activity.Current.TraceId` quando disponível, senão `HttpContext.TraceIdentifier`; ecoar esse valor em `X-Correlation-Id`, abrir scope estruturado de log `IdRastreamento` e emitir contador/histograma com apenas método e código HTTP como dimensões. Não aceitar um ID de correlação do cliente como autoridade e não adicionar pacote.
- **Justificativa:** aproveita rastreamento nativo e padrões W3C quando presentes, fornece ID por requisição e mantém cardinalidade/dados baixos.
- **Impactos positivos/negativos:** facilita busca de logs e métricas básicas; em chamadas sem Activity o ID é local ao serviço e não conecta automaticamente o trace distribuído de entrada.
- **Afetados:** middleware HTTP, inicialização da API, logs, métricas e testes de API.
- **Reversibilidade:** remover middleware/instrumentação sem migração de dados ou mudança do contrato de criação; `X-Correlation-Id` permanece cabeçalho aditivo.

## D035 — Container local independente e configuração externa

- **Etapa:** 9 — Docker e ambiente local.
- **Problema:** executar Usuários com banco local sem compartilhar dependências ou segredos com Identidade.
- **Alternativas:** Compose com banco/API de vários serviços; Compose somente de Usuários; credenciais em arquivos versionados ou interpoladas de ambiente local externo.
- **Decisão adotada:** Dockerfile multi-stage na raiz de `Usuarios/`; Compose local contendo apenas `mysql-usuarios` e `api-usuarios`; MySQL 8.4 com volume e porta host loopback; credenciais, `AllowedHosts`, JWKS, issuer, audience e client ID exigidos por variáveis externas `.env` local não versionadas. Migrations rodam como comando explícito em host com conexão mapeada, nunca no startup do container.
- **Justificativa:** serviço autônomo e dado isolado; reproduz execução local e mantém credenciais fora do repositório e da imagem.
- **Impactos positivos/negativos:** isolamento e persistência local; `.env` precisa ser provisionado, Compose não sobe pronto até migration ser aplicada e HTTPS/JWKS remoto em ambiente Docker exige URL/rede configurada.
- **Afetados:** `Usuarios/Dockerfile`, `Usuarios/docker-compose.yml`, `.dockerignore` e instruções de operação.
- **Reversibilidade:** configurações/portas são alteráveis sem migration; mudança de versão MySQL deve executar testes de compatibilidade.

## D036 — Linha de base dos manifestos Kubernetes

- **Etapa:** 10 — Kubernetes.
- **Problema:** o plano exige Deployment/Service, probes, recursos e mais de uma réplica, mas o ambiente não forneceu namespace, registry, domínio público, recursos medidos ou objetos Secret preenchidos.
- **Alternativas:** inventar destino e valores de produção; ou criar base neutra com imagem local/tag substituível e referências a ConfigMap/Secret provisionados externamente.
- **Decisão adotada:** manifestos no namespace padrão, Deployment com duas réplicas para testar estado compartilhado, Service interno `ClusterIP`, imagem `usuarios-api:etapa-09` substituível pelo pipeline, ConfigMap com porta/host interno e Secret externo `usuarios-api-secrets` referenciado por chaves. Readiness verifica banco/schema; liveness e startup não consultam MySQL/JWKS. Recursos iniciais conservadores são requests de 100m CPU/128Mi e limits de 500m CPU/512Mi.
- **Justificativa:** fornece implantação independente sem valores de emissor/audiência/cliente/URLs inventados; duas réplicas exercitam consistência persistida e ausência de estado local.
- **Impactos positivos/negativos:** manifestos validáveis e escaláveis; valores e imagem devem ser substituídos pelo ambiente real; os recursos são ponto de partida não medido.
- **Afetados:** Deployment, Service, ConfigMap referenciado e configuração externa esperada; não há recurso Secret preenchido no repositório.
- **Reversibilidade:** número de réplicas, imagem e recursos são alteráveis sem migration; alterar nomes/chaves do Secret exige sincronizar o provisionamento externo.

## D037 — Host header das sondas Kubernetes

- **Etapa:** 10 — Kubernetes.
- **Problema:** `AllowedHosts` de produção é restrito ao nome DNS do Service, enquanto probes HTTP podem usar o IP do pod como `Host` e ser recusadas pelo host filtering.
- **Alternativas:** wildcard em produção; remover host filtering; ou definir explicitamente o cabeçalho `Host` nas probes com um hostname permitido.
- **Decisão adotada:** manter `AllowedHosts` restrito e definir `Host: usuarios-api` nas sondas HTTP do Deployment; ConfigMap inclui esse nome e o FQDN no namespace padrão.
- **Justificativa:** conserva proteção contra host-header spoofing sem tornar liveness/readiness indisponíveis por incompatibilidade do host da probe.
- **Impactos positivos/negativos:** probes previsíveis e host allowlist não wildcard; ao mudar namespace/nome do Service, ConfigMap, probes e valores de acesso precisam ser atualizados juntos.
- **Afetados:** `manifestos/kubernetes/configmap.yaml`, `deployment.yaml` e documentação de implantação.
- **Reversibilidade:** mudar o hostname em conjunto nesses recursos; não exige alteração de aplicação/schema.

## D038 — Exigir cardinalidade única das claims de serviço

- **Etapa:** 5 — Autenticação de serviço JWT.
- **Problema:** `HasClaim` autorizaria um token com claim `sub` ou `scope` duplicada se ao menos uma delas correspondesse ao valor esperado; `SingleOrDefault` sobre `iat` também poderia lançar em token com claims duplicadas.
- **Alternativas:** aceitar primeira/qualquer claim; ou tratar múltiplas declarações de identidade de serviço como token malformado.
- **Decisão adotada:** exigir exatamente uma claim `sub`, uma `scope` e uma `iat`; ausentes/duplicadas são token inválido (`401`). Depois da autenticação, `sub` e `scope` singulares são comparados pela política; serviço válido sem os valores autorizados recebe `403`.
- **Justificativa:** elimina ambiguidade de parsing e impede autorização acidental por uma claim duplicada escolhida pelo framework.
- **Impactos positivos/negativos:** interpretação determinística; payloads com claims duplicadas, ainda que assinados, são rejeitados e tratados como falha permanente no cliente atual.
- **Afetados:** `ManipuladorAutenticacaoServico`, política de criação e testes JWT.
- **Reversibilidade:** pode-se relaxar apenas com contrato explícito de representação de `scope` (por exemplo, lista única) e testes; não escolher arbitrariamente uma claim duplicada.

## D039 — Testes HTTP da API com MySQL real

- **Etapa:** 11 — Compatibilidade e integração.
- **Problema:** mocks não exercitam binding HTTP, autenticação da rota, middleware, EF Core, migrations, constraints e concorrência ponta a ponta dentro da API de Usuários.
- **Alternativas:** apenas testes de controller com Repository substituto; ou WebApplicationFactory/TestServer com Repository real e MySQL Testcontainers.
- **Decisão adotada:** adicionar suíte de integração da API de Usuários usando MySQL 8.4 Testcontainers, migration real, autenticação JWT assinada por chave efêmera e fornecedor JWKS substituto com documento no formato real.
- **Justificativa:** cobre a fronteira HTTP + persistência MySQL sem compartilhar banco ou código de produção com Identidade; E2E com a Identidade em execução permanece separado e condicionado à disponibilidade do serviço/configuração.
- **Impactos positivos/negativos:** testa transação e status reais da API; requer Docker e mais tempo de teste; JWKS substituto não prova conectividade real ao processo da Identidade.
- **Afetados:** `Usuarios.API.Testes.csproj`, referência de teste à Infraestrutura, Testcontainers e classes de integração.
- **Reversibilidade:** remover suíte/container reduz cobertura significativa; pode migrar para E2E externo sem alterar contrato da API.

## D040 — Reclassificar corrida observada após leitura de perfil

- **Etapa:** 11 — Compatibilidade e integração.
- **Problema:** os testes concorrentes reais demonstraram uma janela em que a requisição perdedora lê operação ausente, espera a primeira transação confirmar o perfil e então encontra perfil existente antes da verificação final da operação; retornar conflito nesse ponto classificaria incorretamente uma repetição idêntica como `409`.
- **Alternativas:** sempre retornar conflito após encontrar perfil; ou reler a chave de operação dentro da mesma transação e classificar como repetição somente se `IdentidadeId` e chave coincidirem.
- **Decisão adotada:** ao encontrar perfil existente na leitura de preflight, reler o registro da operação dentro da transação; se a mesma chave estiver agora confirmada para o mesmo `IdentidadeId`, retornar `RepeticaoIdempotente`; caso contrário, `Conflito`.
- **Justificativa:** respeita a regra idempotente e foi orientada por teste MySQL com requisições simultâneas reais; não transforma outra chave em sucesso.
- **Impactos positivos/negativos:** corrige uma corrida legítima entre transações; adiciona uma consulta ao caminho de duplicidade/confito.
- **Afetados:** `RepositorioPerfis.CriarAtomicoAsync` e testes de integração concurrentes.
- **Reversibilidade:** reversível, mas reintroduz a classificação incorreta do caso de resposta simultânea; o teste de regressão deve permanecer.

## D041 — Desabilitar cache de provedores criptográficos para chaves JWKS efêmeras

- **Etapa:** 5/11 — Autenticação e integração.
- **Problema:** o manipulador carrega a chave pública de cada documento JWKS em um objeto RSA transitório e o descarta ao fim da validação; o cache global de provedores criptográficos poderia reter provedor ligado a objeto descartado e interferir com rotações/testes que reutilizam `kid`.
- **Alternativas:** usar cache padrão com chave RSA mantida viva por toda a vida do processo; ou criar `CryptoProviderFactory` com cache de provedores de assinatura desabilitado para cada chave lida do JWKS.
- **Decisão adotada:** desabilitar cache de provedores criptográficos nas chaves públicas transitórias do consumidor JWKS e manter o RSA derivado apenas durante a operação de validação.
- **Justificativa:** ciclo de vida de chave explícito, evita estado global associado à chave transitória e se alinha à prática do emissor da Identidade, que desabilita cache de provedores para suas chaves temporárias.
- **Impactos positivos/negativos:** evita reuso de provider sobre RSA descartado e reduz problemas em rotação; pode aumentar pequenas alocações por validação, sem impacto considerado no volume desta integração.
- **Afetados:** `ManipuladorAutenticacaoServico` e testes de assinatura/repetição/rotação.
- **Reversibilidade:** reversível se as chaves RSA forem mantidas vivas e um cache gerenciado por ciclo de vida for implementado; requer regressão de concorrência/rotação.

## D042 — Terminar HTTPS na própria API em ambientes de implantação

- **Etapa:** 7/10 — Segurança operacional e Kubernetes.
- **Problema:** o container base escuta HTTP em 8080; `UseHttpsRedirection` sozinho não configura TLS e, sem endpoint/certificado, não satisfaz o transporte HTTPS exigido entre serviços fora de Development.
- **Alternativas:** confiar em TLS de um proxy/mesh externo sem contrato definido; ou configurar um endpoint Kestrel HTTPS com certificado externo e manter HTTP apenas para redirect/health interno.
- **Decisão adotada:** Compose local usa Development e HTTP isolado em loopback. Para Kubernetes/Production, provisionar certificado PFX externo com SAN para o Service DNS, montar como Secret somente leitura, configurar endpoint HTTPS Kestrel em 8443 e publicar Service port 443 para esse endpoint; probes HTTPs usam o endpoint. A confiança do emissor no certificado/CA é pré-requisito do ambiente chamador.
- **Justificativa:** cumpre HTTPS service-to-service sem inserir certificado/segredo na imagem nem depender de gateway como fronteira de segurança.
- **Impactos positivos/negativos:** TLS termina no processo Usuários e conexão é criptografada até a API; exige gestão/rotação do certificado e distribuição da CA confiável aos clientes, especialmente Identidade.
- **Afetados:** ConfigMap/Deployment/Service Kubernetes, Secret externo `usuarios-api-secrets`, documentação operacional e configuração externa do consumidor.
- **Reversibilidade:** é possível migrar a terminação TLS para mesh/proxy se aprovado, com reavaliação de threat model; manter HTTPS no trecho entre serviço chamador e fronteira confiável.

