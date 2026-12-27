# Plano de Implementação 1 — API de Usuários

> **Idioma e nomenclatura:** documentação, mensagens e identificadores próprios em português brasileiro; nomes oficiais de protocolos, bibliotecas, ferramentas, propriedades de framework e contratos externos permanecem conforme suas especificações.
>
> **Estado:** execução autorizada pela solicitação atual. As decisões P1–P9 foram resolvidas e registradas em [DECISOES_TOMADAS_IMPLEMENTACAO_1.md](./DECISOES_TOMADAS_IMPLEMENTACAO_1.md); a arquitetura correspondente está atualizada. Nenhuma consulta, atualização, exclusão, desativação ou autenticação de usuário final pertence à primeira versão.

## 1. Objetivo e escopo

Organizar a implementação incremental, verificável e independente da API de Usuários para atender exclusivamente:

`POST /api/v1/usuarios`

A rota cria um perfil associado a `IdentidadeId`, recebe `Idempotency-Key` e autentica a chamada por JWT de serviço emitido pela API de Identidade. O banco lógico, migrations, testes, containerização e implantação pertencem à solução independente de Usuários.

Os valores concretos de emissor/audiência/cliente são externos; este plano não os inventa nem altera a API de Identidade. A validação ponta a ponta depende de ambas as APIs disponíveis. Uma necessidade de reprocessar eventos que a Identidade encaminhou a `RevisãoNecessária` continua sendo pendência operacional/de implementação da Identidade, não um caso de uso de Usuários.

## 2. Pré-requisitos e decisões resolvidas

P1–P9 foram resolvidas sob a autorização desta execução; decisões, alternativas, impactos e reversibilidade estão registradas em `DECISOES_TOMADAS_IMPLEMENTACAO_1.md`. O restante do plano segue a arquitetura atualizada. Antes de cada etapa, conferir a decisão registrada e verificar que a implementação não a contradiz; não há espera por aprovação entre etapas nesta execução.

| Decisão resolvida | Registro | Dependência principal |
|---|---|---|
| P1 — `IdentidadeId` como chave primária | D001 | Etapas 2, 4 e contratos futuros |
| P2 — retenção idempotente sem expiração | D002 | Etapas 3 e 4 |
| P3 — respostas `201`/`200` sem corpo | D003 | Etapa 6 e contrato de integração |
| P4 — confiança na Outbox/cliente autorizado sem consulta à Identidade | D004 | Etapas 3 e 6 |
| P5 — chave GUID `D` estrita e normalização | D005 | Etapas 3, 4 e 6 |
| P6 — rejeitar propriedades JSON adicionais | D006 | Etapas 3 e 6 |
| P7 — provedor e versão MySQL/EF Core | D007 | Etapa 4 |
| P8 — não usar chave JWKS após `max-age` | D008 | Etapa 5 |
| P9 — transação local e unicidade persistente | D009 | Etapas 3–4 |

Fatos de integração a preservar: rota `POST /api/v1/usuarios`, campo de negócio `IdentidadeId`, header `Idempotency-Key`, JWT de serviço RS256 com `scope=perfis:criar`, `sub` de cliente configurado, `iss`, `aud`, `exp`, `nbf` quando presente e `kid`; status `201`/`200` sucesso, `400` validação, `409` conflito, `408`/`429`/`5xx` transitórios e outros `4xx` permanentes no cliente atual da Identidade. Valores concretos de configuração vêm do ambiente, nunca de defaults inventados.

## 3. Dependências entre etapas

As etapas abaixo são apresentadas em ordem de entrega. Algumas podem avançar em paralelo somente quando seus pré-requisitos e decisões registradas forem independentes.

| Etapa | Depende de | Pode avançar em paralelo |
|---|---|---|
| 1. Preparação e estrutura | Autorização de execução já concedida; arquitetura e decisões atualizadas | Não |
| 2. Domínio | Etapa 1; decisão D001 | Etapa 5 após Etapa 1 e D008 |
| 3. Aplicação | Etapas 1–2; D002, D004, D005, D006 e D009 | Etapa 5 |
| 4. Persistência | Etapas 1–3; D001, D002, D005, D007 e D009 | Etapa 5 |
| 5. JWT/JWKS | Etapa 1; valores externos e D008 | Etapas 2–4 |
| 6. API HTTP | Etapas 3 e 5; D003, D004, D005 e D006 | Etapas 7–8 podem preparar contratos de teste |
| 7. Segurança operacional | Etapas 1, 4 e 6 | Etapa 8 |
| 8. Logs e observabilidade | Etapa 1 e contratos HTTP definidos | Etapa 7 |
| 9. Docker e ambiente local | Etapas 4, 6–8 | Não |
| 10. Kubernetes | Etapas 7 e 9 | Não |
| 11. Integração com Identidade | Etapas 4–6; ambiente/credenciais de teste disponíveis | Não; não alterar Identidade neste plano |
| 12. Auditoria final | Etapas 1–11 ou bloqueios externos explicitamente registrados | Não |

## 4. Etapa 1 — Preparação e estrutura da solução

**Objetivo:** criar o esqueleto isolado de Usuários e validar a arquitetura de projetos sem implementar comportamento de negócio.

**Escopo:** `Usuarios.sln`; `codigo-fonte/Usuarios.API/`, `Usuarios.Aplicacao/`, `Usuarios.Dominio/` e `Usuarios.Infraestrutura/`; projetos de teste em `testes/`; documentação de Usuários. Instruções locais só serão adicionadas se houver necessidade registrada.

**Dependências:** autorização de execução já concedida e arquitetura atualizada. Não é necessário decidir campos do perfil; adicionar o provedor de persistência somente na Etapa 4 conforme D007.

**Implementação:**
- Criar a solução independente e os quatro projetos de produção.
- Criar projetos de testes de Domínio, Aplicação, Infraestrutura e API.
- Configurar referências: API → Aplicação; API → Infraestrutura somente na composição; Aplicação → Domínio; Infraestrutura → Aplicação e Domínio.
- Configurar destino .NET 10, tipos anuláveis e convenções já usadas pelo repositório, sem incluir pacote de persistência antes da Etapa 4.
- Criar a estrutura de documentação e registrar as regras de idioma/nomenclatura aplicáveis.

**Regras arquiteturais:** nenhum projeto consulta banco, chama Identidade ou introduz endpoint funcional nesta etapa. Não copiar código/projetos da Identidade nem criar dependência entre soluções.

**Validação e conclusão:** restore e build iniciais sem erros; conferir referências de projetos e que a API referencia Infraestrutura apenas para composição; executar os testes de estrutura disponíveis. Nenhum segredo ou dado de ambiente deve ser versionado.

## 5. Etapa 2 — Domínio

**Objetivo:** definir o conceito mínimo de perfil e suas invariantes, sem infraestrutura ou dados pessoais fora do escopo.

**Escopo:** `Usuarios.Dominio/` e `Usuarios.Dominio.Testes/`.

**Dependências:** Etapa 1 e decisão D001 registrada.

**Implementação:**
- Modelar perfil contendo somente a referência `IdentidadeId`; não criar nome, endereço, telefone, estado, preferências ou timestamps cadastrais não definidos para a primeira versão.
- Expressar a invariante de que uma identidade pode ter no máximo um perfil sem assumir que validação em memória substitui a restrição do banco.
- Manter o identificador originado na Identidade; o Domínio não gera nem valida existência consultando serviço externo.
- Definir as regras mínimas para identidade vazia/inválida de acordo com o tipo acordado.

**Regras arquiteturais:** Domínio independente de HTTP, EF Core, MySQL, JWT e outras camadas; nomes próprios em português.

**Validação e conclusão:** testes unitários para criação válida e invariantes; build do Domínio e testes; nenhum campo pessoal ou dependência de infraestrutura introduzido.

## 6. Etapa 3 — Contratos e camada de Aplicação

**Objetivo:** implementar o caso de uso idempotente de criação e seus contratos sem acesso direto a dados ou transporte HTTP.

**Escopo:** `Usuarios.Aplicacao/`, interfaces de repositório e `Usuarios.Aplicacao.Testes/`.

**Dependências:** Etapas 1–2; decisões D002, D004, D005, D006 e D009 registradas.

**Implementação:**
- Definir DTO de entrada com somente `IdentidadeId` como campo de negócio.
- Definir resultado `Sucesso`, `Valor` e `Erros` e resultados de criação necessários para mapear `201`, `200`, `400` e `409` sem o controlador reinterpretar regras.
- Definir interfaces de repositório para perfil, idempotência/transação e verificação de disponibilidade/esquema conforme necessário.
- Implementar serviço/caso de uso para identidade sem perfil, repetição com mesma chave/conteúdo, chave reutilizada com conteúdo divergente e chave diferente para identidade já perfilada.
- Aplicar as validações de GUID e propriedades JSON conforme D005/D006; não tratar o formato atual do emissor como requisito além do que foi registrado.
- Implementar tratamento `try/catch`, registro seguro e propagação correta de cancelamento.
- Definir igualdade de conteúdo com base nos campos de negócio aceitos, inicialmente `IdentidadeId`, segundo D006; não incluir chave, token ou segredo como conteúdo nem adicionar algoritmo de impressão digital sem decisão registrada.

**Regras arquiteturais:** Aplicação depende apenas de Domínio e abstrações próprias; não recebe `DbContext`, não executa SQL/HTTP e não decide status HTTP. Não reprocessar a Outbox nem alterar estado de Identidade.

**Validação e conclusão:** testes unitários para todos os resultados idempotentes, validação, exceções, cancelamento e colisões concorrentes simuladas; as regras devem permanecer determinísticas sem banco real.

## 7. Etapa 4 — Persistência e Infraestrutura

**Objetivo:** persistir perfil e operação idempotente com as garantias de consistência e concorrência definidas em D001/D002/D005/D007/D009 para MySQL.

**Escopo:** `Usuarios.Infraestrutura/`, mapeamentos EF Core, repositórios, migrations e `Usuarios.Infraestrutura.Testes/`.

**Dependências:** Etapas 1–3; decisões D001, D002, D005, D007 e D009 registradas. Se qualquer decisão for revertida, atualizar arquitetura e migrations antes de prosseguir.

**Implementação:**
- Selecionar e justificar provedor/versão compatível com .NET 10 e EF Core 10; validar suporte às versões de MySQL utilizadas e ao mecanismo de migrations.
- Criar `DbContext` próprio, configuração de entidades e migration inicial do banco lógico de Usuários.
- Garantir unicidade de `IdentidadeId` no banco por chave primária conforme D001, e unicidade persistente da chave de operação conforme D009.
- Armazenar dados mínimos; nenhuma chave estrangeira ou consulta ao banco da Identidade.
- Persistir perfil e operação idempotente na mesma transação local; em violação de unicidade, reler estado confirmado pelo repositório e aplicar o resultado correto sem converter divergência em sucesso, conforme D009.
- Garantir consistência e concorrência entre requisições/instâncias pelo mecanismo definido em D009; não depender apenas de locks em memória.
- Aplicar a retenção sem expurgo automático conforme D002.
- Implementar o repositório de verificação do banco/esquema usado pela prontidão; EF Core e SQL ficam encapsulados no repositório.
- Criar testes com MySQL real via Testcontainers 4.17.0, conforme D015, cobrindo migrations, restrições, transação e concorrência.

**Regras arquiteturais:** repositórios são os únicos componentes que executam operações ordinárias no banco. Não compartilhar `DbContext`, conexão lógica, tabela ou migration com Identidade. Credenciais são externas.

**Validação e conclusão:** aplicar migrations em banco descartável; demonstrar repetição, conflitos de chave/conteúdo, identidade duplicada e corridas concorrentes com múltiplas conexões; provar atomicidade por rollback sem perfil/operação órfãos.

## 8. Etapa 5 — Autenticação de serviço JWT e JWKS

**Objetivo:** aceitar somente chamadas de serviço autenticadas e autorizadas, com validação de chaves rotacionáveis e falha fechada.

**Escopo:** autenticação/autorização na API, abstração de obtenção JWKS, configuração externa, cache e testes de API/segurança.

**Dependências:** Etapa 1; valores externos para endereço JWKS, emissor, audiência e cliente permitido; decisão D008.

**Implementação:**
- Validar assinatura exclusivamente RS256, `iss`, `aud`, `exp`, `nbf` quando presente, `kid`, `sub` de cliente permitido e escopo `perfis:criar`.
- Obter valores esperados de configuração externa. Não inventar endereços, emissor, audiência, identificador de cliente, segredos ou identificadores.
- Respeitar `Cache-Control: public, max-age=60` publicado pela Identidade; buscar JWKS uma vez quando `kid` for desconhecido.
- Se uma chave ainda estiver utilizável e confiável no cache, validar com ela durante indisponibilidade do endpoint. Quando cache não tiver chave utilizável e não for possível obter JWKS válido, negar a requisição com `503` e `Retry-After` quando houver estimativa segura.
- Se atualização bem-sucedida não contiver `kid`, ou assinatura/declarações forem inválidas, responder `401`; token autenticado sem cliente/escopo autorizado recebe `403`. Nunca aceitar sem validar nem repetir indefinidamente erro de configuração comprovado.
- Manter falha de JWKS restrita à requisição que não pode ser validada; não ligar essa dependência à vitalidade/prontidão.

**Regras arquiteturais:** separar política de serviço da eventual política de usuário final; a primeira versão só registra a política de criação. Esta etapa valida o cliente e suas declarações; conforme D004, isso não consulta a Identidade nem prova individualmente a existência de `IdentidadeId`.

**Validação e conclusão:** testar assinatura, algoritmo alternativo, emissor, audiência, `exp`, `nbf`, `kid`, `sub`, escopo, JWKS renovado uma vez, rotação com chaves sobrepostas, cache válido/expirado, indisponibilidade, `401`, `403`, `503` e `Retry-After`. Nenhum cenário deve permitir acesso sem chave confiável.

## 9. Etapa 6 — API e contrato HTTP

**Objetivo:** expor somente o endpoint de criação idempotente segundo as decisões D003–D006 e o contrato estabelecido.

**Escopo:** controlador e configuração HTTP em `Usuarios.API/`, DTO/resultados em Aplicação, OpenAPI e `Usuarios.API.Testes/`.

**Dependências:** Etapas 3 e 5; decisões D003–D006 registradas. Se uma decisão for revisada, atualizar contrato e testes antes de alterar o endpoint.

**Implementação:**
- Implementar exclusivamente `POST /api/v1/usuarios`.
- Ler `Idempotency-Key` e corpo JSON contendo `IdentidadeId`; validar forma, presença e propriedades extras conforme decisão registrada.
- Proteger a rota com política exclusiva do cliente de serviço e escopo `perfis:criar`.
- Delegar operação ao serviço da Aplicação; controlador apenas converte `Sucesso`/`Valor`/`Erros` em HTTP.
- Mapear `201` para criação, `200` para repetição idempotente, `400` validação, `409` conflito, `401` autenticação, `403` autorização e `503` indisponibilidade necessária do JWKS; `408`, `429` e outros `5xx` são transitórios conforme o contrato da Identidade.
- Retornar sucesso sem corpo nem `Location`, conforme D003; respostas de erro não expõem SQL, claims completos, caminhos de arquivos, exceções ou segredos.
- Documentar rota, header, autenticação, esquema de requisição e respostas no OpenAPI em português.

**Regras arquiteturais:** nenhum acesso a banco nem regra de negócio no controlador; não adicionar GET, PUT, PATCH, DELETE, rota de administração ou autenticação de usuário final.

**Validação e conclusão:** testes de API para JSON válido/inválido/extra conforme D006, header e formato conforme D005, autenticação/autorização, todos status mapeados, sucesso sem corpo conforme D003 e ausência de detalhes internos em resposta/log.

## 10. Etapa 7 — Segurança operacional e verificações de saúde

**Objetivo:** operar a API com transporte/configuração segura e verificações de saúde que distinguem falha do processo, banco/esquema e dependências externas.

**Escopo:** configuração ASP.NET Core, verificações de saúde, abstração de Aplicação e repositório de disponibilidade, testes da API.

**Dependências:** Etapas 1, 4 e 6; requisitos de esquema e prontidão desta arquitetura.

**Implementação:**
- Exigir HTTPS fora de desenvolvimento; restringir HTTP local explicitamente a loopback/opt-in.
- Configurar `AllowedHosts`, headers encaminhados e peers/proxies confiáveis; não confiar em headers de qualquer cliente.
- Implementar `/health/live` para indicar apenas que o processo está ativo, sem verificar MySQL ou JWKS.
- Implementar `/health/ready` para verificar conectividade MySQL, presença/compatibilidade do esquema e migrations pendentes quando tecnicamente confiável; não aplicar migrations.
- A verificação de saúde na API consome a abstração da Aplicação; o repositório da Infraestrutura executa as operações EF Core/SQL necessárias. Não criar exceção de `DbContext` na API/Aplicação. Se a prova de esquema exigir metadados adicionais, confiná-la ao repositório e documentar o mecanismo.
- Não reprovar prontidão nem reiniciar pods exclusivamente por falha JWKS; a chamada que não possa validar token retorna `503`.

**Regras arquiteturais:** somente repositórios acessam o banco; migrations são etapa explícita controlada; verificações de saúde não revelam configuração, connection string ou detalhes internos.

**Validação e conclusão:** testar banco ausente, migration pendente, esquema incompatível, prazo excedido, vitalidade saudável com banco/JWKS indisponíveis e prontidão saudável apesar de JWKS indisponível. Confirmar que a resposta pública é genérica e sem segredos.

## 11. Etapa 8 — Logs e observabilidade

**Objetivo:** tornar criação e falhas operacionais rastreáveis sem expor dados sensíveis.

**Escopo:** registros estruturados, correlação HTTP, métricas e documentação operacional na API/Aplicação/Infraestrutura.

**Dependências:** Etapa 1; alinhar nomes e eventos aos casos de uso e endpoints das etapas 3–7. Pode preparar contratos em paralelo às etapas 7 e 9.

**Implementação:**
- Aplicar exatamente `[NomeArquivo.NomeMetodo] Mensagem relevante.` em português.
- Registrar início/resultado da operação, categoria de erro e correlação útil, evitando chave idempotente em claro, JWT, header Authorization, corpo completo, dados pessoais, segredos e chaves.
- Definir correlação de requisições e propagação do identificador de rastreamento sem confiar nele como autorização.
- Instrumentar métricas de latência, volume, status, conflitos idempotentes e dependências sem identificadores pessoais ou cardinalidade excessiva.
- Preparar compatibilidade futura com OpenTelemetry sem adicionar dependência de observabilidade sem aprovação.

**Regras arquiteturais:** não registrar claims/tokens nem conteúdo de perfil; exceções técnicas permanecem nos logs seguros, não em HTTP.

**Validação e conclusão:** revisar amostras de logs para sucesso, conflito, falha JWKS e falha MySQL; verificar ausência dos dados proibidos e formato exato do prefixo.

## 12. Etapa 9 — Docker e ambiente local

**Objetivo:** empacotar e executar Usuários isoladamente em desenvolvimento local.

**Escopo:** `Usuarios/Dockerfile`, Compose próprio e documentação de execução/configuração.

**Dependências:** etapas 4, 6, 7 e 8; provedor definido em D007 e modelo de configuração externa definido.

**Implementação:**
- Criar Dockerfile multi-stage para .NET 10, execução sem privilégios e sem arquivos/segredos de desenvolvimento na imagem.
- Criar Docker Compose exclusivo de Usuários com MySQL/banco lógico e volume de Usuários isolados; não iniciar Identidade ou Intermediário como dependências obrigatórias.
- Externalizar conexão, emissor/audiência/cliente e endereço JWKS; valores de teste isolados e não versionados.
- Executar migrations por operação explícita controlada, não automaticamente em cada inicialização da API.

**Regras arquiteturais:** imagem e volume não compartilham banco/tabelas de Identidade; nenhum segredo embutido; não publicar credenciais de teste.

**Validação e conclusão:** build da imagem, subida local, verificações de saúde, criação/repetição idempotente no banco isolado, persistência após reinício e inspeção da imagem/logs para excluir segredos.

## 13. Etapa 10 — Kubernetes

**Objetivo:** preparar implantação independente e segura, incluindo execução com mais de uma réplica.

**Escopo:** manifestos próprios de Usuários para Deployment, Service, ConfigMaps e referências a Secrets externos, probes e recursos.

**Dependências:** etapas 7 e 9; procedimento controlado de migrations definido.

**Implementação:**
- Criar Deployment e Service exclusivos; configurar réplicas por ambiente, requests/limits, usuário não privilegiado e atualização progressiva.
- Configurar probes para `/health/live` e `/health/ready`, sem dependência de JWKS e sem reinícios por falha externa de chaves.
- Manter banco MySQL externo ao pod, banco lógico separado, configurações não secretas em ConfigMap e credenciais/chaves via gerenciador externo de Secrets.
- Planejar aplicação controlada de migrations antes de distribuir a nova versão; não permitir que cada réplica as aplique na inicialização.
- Garantir idempotência e concorrência por banco compartilhado entre réplicas, não memória local.

**Regras arquiteturais:** não versionar objetos com valor de segredo; não compartilhar deployment ou serviço com Identidade; não atribuir à API de Usuários o reprocessamento da Outbox alheia.

**Validação e conclusão:** validar manifestos e rollout em ambiente de teste com múltiplas réplicas; testar probes em falha MySQL/JWKS, configuração externa, expansão concorrente e ausência de segredos.

## 14. Etapa 11 — Testes de integração e compatibilidade com Identidade

**Objetivo:** provar o contrato entre serviços e os cenários distribuídos sem mudar a implementação da Identidade neste plano.

**Escopo:** testes de contrato/integração de Usuários; configuração de ambiente controlado com Identidade e MySQL; registros de evidência.

**Dependências:** etapas 4–6; ambiente de Identidade acessível, valores de configuração externos e decisões D001–D009 aplicadas.

**Implementação:**
- Validar `POST`, `IdentidadeId`, `Idempotency-Key`, JWT emitido pela Identidade e consumo do JWKS real.
- Verificar criação (`201`), mesma chave/conteúdo (`200`), mesma chave/conteúdo diferente (`409`) e chave diferente para identidade existente (`409`), conforme contrato estabelecido e D003.
- Simular resposta perdida após commit e repetir a mesma chave; comprovar ausência de perfil duplicado.
- Exercitar `400`, `401`, `403`, `408`, `429`, `503`/outros `5xx`, timeout, indisponibilidade JWKS e `Retry-After`.
- Registrar que o cliente atual da Identidade trata `401`/`403` como permanentes; validar que a API de Usuários não reclassifica esses status. Não automatizar tentativas sem limite.
- Executar ponta a ponta quando as duas APIs estiverem disponíveis; se não, marcar o teste remoto como bloqueado por dependência externa e manter testes de contrato determinísticos.

**Regras arquiteturais:** não alterar arquivos/código/testes da Identidade nesta etapa; qualquer necessidade de reprocessar `RevisãoNecessária` é encaminhada como pendência bilateral da Identidade.

**Validação e conclusão:** relatórios de testes de contrato e de cenários de falha; registrar limitações externas sem declarar ponta a ponta quando não executada.

## 15. Etapa 12 — Auditoria final

**Objetivo:** verificar que a primeira versão atende às decisões registradas e está pronta para implantação controlada.

**Escopo:** toda a solução `Usuarios.sln`, testes, migrations, dependências e documentação de Usuários.

**Dependências:** etapas 1–11 concluídas; decisões registradas; pendências bilaterais da Identidade identificadas sem serem implementadas por este plano.

**Implementação e verificações:**
- Build Release com warnings/erros registrados.
- Executar testes unitários, API, infraestrutura, MySQL/Testcontainers e concorrência em todos os projetos.
- Validar migrations, snapshot do modelo e compatibilidade do esquema com a versão da aplicação.
- Executar testes de autenticação, JWKS, rotação, cache, falhas `401`/`403`/`503`, idempotência e resposta perdida.
- Auditar dependências vulneráveis; revisar logs, respostas, imagem e manifestos para detectar segredos/dados pessoais.
- Rever arquitetura, OpenAPI, configuração externa, independência de bancos e ausência de endpoints futuros no artefato inicial.
- Produzir relatório final de resultados, comandos, evidências, limitações e pendências.

**Regras arquiteturais:** não declarar como concluído teste ponta a ponta não executado; não corrigir falhas alterando Identidade ou aprovando implicitamente decisões pendentes.

**Validação e conclusão:** release aprovado, suíte relevante verde, migrations verificadas, auditoria registrada e revisão documental concluída. Falha ou pendência bloqueadora mantém a etapa aberta e é relatada antes de implantação.

**Resultado desta execução — etapa concluída:**
- `dotnet test Usuarios.sln --configuration Release`: 52 aprovados, 0 falhas, 0 ignorados (Domínio 2, Aplicação 12, Infraestrutura 10, API 28), incluindo testes MySQL/Testcontainers.
- `dotnet build Usuarios.sln --configuration Release`: êxito, 0 avisos e 0 erros.
- `dotnet ef migrations has-pending-model-changes`: sem alterações pendentes no modelo.
- `dotnet list Usuarios.sln package --vulnerable --include-transitive`: nenhum pacote vulnerável reportado pelas fontes NuGet consultadas.
- `docker compose config --quiet`: configuração válida com valores locais fictícios de validação; nenhuma credencial real foi usada para essa verificação.
- `docker build --tag usuarios-api:etapa-09`: imagem construída; container temporário dessa imagem serviu OpenAPI com HTTP 200 e somente o caminho `/api/v1/usuarios`. O container temporário foi removido.
- `/health/live` e `/health/ready` retornaram HTTP 200 no Compose já em execução. O dry-run server-side dos manifestos Kubernetes aceitou ConfigMap, Deployment e Service; nenhum recurso foi aplicado ao cluster.
- Testes completos ponta a ponta com a API de Identidade não executados: ela não estava provisionada para esse cenário. A compatibilidade permanece coberta pelos testes HTTP/contrato executados, sem declarar E2E.
- O workspace não possui metadados Git; portanto, não foi possível gerar/revisar um diff Git. As alterações desta implementação ficaram no escopo `Usuarios/`; Identidade e Gateway não foram modificados.

**Estado:** etapa 12 concluída; as etapas 1–12 do plano foram executadas. A implantação real ainda depende de provisionar Secrets/certificado e configuração externa do ambiente, e não foi realizada nesta execução.

## 16. Fora do escopo do plano

Não implementar consultas, atualizações, exclusão/desativação, campos pessoais, administração de perfis ou autenticação de usuário final. Também não implementar alteração no classificador HTTP, recuperação ou reprocessamento de eventos em `RevisãoNecessária` da API de Identidade. Esses temas exigem decisão/plano próprios e aprovação bilateral quando afetarem os serviços.
