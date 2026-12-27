# Arquitetura do Gateway

> **Estado:** arquitetura de referência da implementação autorizada. As decisões de execução e seus impactos estão em [DECISOES_TOMADAS_IMPLEMENTACAO_1.md](./DECISOES_TOMADAS_IMPLEMENTACAO_1.md); o plano e os resultados são registrados em [PLANO_IMPLEMENTACAO_1.md](./PLANO_IMPLEMENTACAO_1.md).
>
> **Idioma e nomenclatura:** documentação, mensagens e identificadores próprios em português brasileiro. Nomes oficiais de protocolos, bibliotecas, padrões e APIs permanecem conforme especificados.

## 1. Objetivo e responsabilidade

O Gateway é a única entrada HTTP externa planejada para as APIs internas. Sua responsabilidade é receber tráfego, aplicar somente controles transversais aprovados e encaminhar requisições para destinos configurados. A tecnologia definida pelo projeto é ASP.NET Core, YARP e .NET 10.

O Gateway não é uma API de negócio nem um serviço de identidade. Não cadastra, autentica credenciais, emite ou renova tokens, cria perfis, valida regras de domínio, consulta bancos ou coordena a Outbox. Ele não substitui a autenticação e autorização implementadas em cada serviço de destino.

## 2. Inventário verificado

- Na auditoria arquitetural inicial, `Gateway/` continha somente documentação. A solução e artefatos de execução são criados nesta implementação autorizada.
- Não foram encontrados `AGENTS.md` ou instruções Copilot aplicáveis ao Gateway ou compartilhadas na raiz. Existe instrução em `Identidade/.github/`, mas seu escopo é a API de Identidade; ela foi lida como referência, não é uma instrução local do Gateway.
- Não havia `Gateway/documentacao/` nem `ARQUITETURA.md` para revisão incremental. Este documento é a primeira versão.
- O nome atual da aplicação e do diretório físico é `Gateway/`. `Intermediario` é apenas a nomenclatura histórica ainda presente em `CONTEXTO_PROJETO.md` e em referências dos microsserviços. Não renomear automaticamente nem recriar diretórios `Intermediario/` ou `Gateway/`. A atualização do contexto compartilhado fica como pendência futura, fora deste escopo.
- Documentação lida: [`CONTEXTO_PROJETO.md`](../../CONTEXTO_PROJETO.md); [`Identidade/.github/copilot-instructions.md`](../../Identidade/.github/copilot-instructions.md); [arquitetura](../../Identidade/documentacao/ARQUITETURA.md), [plano](../../Identidade/documentacao/PLANO_IMPLEMENTACAO_1.md), [operação de container/Kubernetes](../../Identidade/documentacao/OPERACAO_CONTAINER_KUBERNETES.md), [decisões](../../Identidade/documentacao/DECISOES_TOMADAS_PELO_LUNA_NA_IMPLEMENTACAO.md); [arquitetura](../../Usuarios/documentacao/ARQUITETURA.md), [plano](../../Usuarios/documentacao/PLANO_IMPLEMENTACAO_1.md), [operação de container](../../Usuarios/documentacao/OPERACAO_CONTAINER.md), [decisões](../../Usuarios/documentacao/DECISOES_TOMADAS_IMPLEMENTACAO_1.md).
- Fontes de serviço inspecionadas: [CadastrosController.cs](../../Identidade/codigo-fonte/Identidade.API/Controladores/CadastrosController.cs), [AutenticacaoController.cs](../../Identidade/codigo-fonte/Identidade.API/Controladores/AutenticacaoController.cs), [ChavesPublicasController.cs](../../Identidade/codigo-fonte/Identidade.API/Controladores/ChavesPublicasController.cs), [Inicializacao.cs](../../Identidade/codigo-fonte/Identidade.API/Inicializacao.cs), [IntegracaoHttpUsuarios.cs](../../Identidade/codigo-fonte/Identidade.Infraestrutura/IntegracaoHttpUsuarios.cs), [TestesIntegracaoHttpUsuarios.cs](../../Identidade/testes/Identidade.Infraestrutura.Testes/TestesIntegracaoHttpUsuarios.cs), [ControladorUsuarios.cs](../../Usuarios/codigo-fonte/Usuarios.API/Controladores/ControladorUsuarios.cs), [Program.cs](../../Usuarios/codigo-fonte/Usuarios.API/Program.cs), [ManipuladorAutenticacaoServico.cs](../../Usuarios/codigo-fonte/Usuarios.API/Seguranca/ManipuladorAutenticacaoServico.cs) e [ServicoConsultaChavesPublicas.cs](../../Usuarios/codigo-fonte/Usuarios.Infraestrutura/Seguranca/ServicoConsultaChavesPublicas.cs).
- Também foram inspecionados os `appsettings`, projetos `.csproj`, Dockerfiles, Compose e Services/Deployments/ConfigMaps Kubernetes relevantes de Identidade e Usuários. Nenhum arquivo desses serviços foi alterado.
- **Estado atual verificado:** Usuários tem código, testes, Dockerfile e manifestos Kubernetes; o contêiner local existente respondeu HTTP 200 em `/health/live` e `/health/ready`. Identidade tem os cinco endpoints externos e a integração Outbox→Usuários direta no código. A API de Identidade não estava executando no ambiente de teste durante a validação inicial.
- O Service Kubernetes atual de Identidade expõe somente HTTP na porta 80; não foi encontrado listener TLS interno no Deployment/Dockerfile inspecionado. A Service Kubernetes de Usuários expõe HTTPS na porta 443. A rota inicial do Gateway aponta apenas à Identidade; não alterar esses serviços nem afirmar TLS Gateway→Identidade validado.

## 3. Decisões arquiteturais estabelecidas

As decisões abaixo vêm do contexto do projeto, dos contratos documentados ou dos requisitos desta revisão; não dependem de decisões novas do Gateway:

1. O sistema tem três aplicações independentes, com responsabilidade, testes, implantação e ciclo de vida próprios: Gateway, Identidade e Usuários. O nome atual é Gateway; `Intermediario` é histórico.
2. O Gateway recebe tráfego externo e encaminha-o às APIs internas com ASP.NET Core, YARP e .NET 10.
3. Identidade é dona de cadastro de identidade, credenciais, autenticação e tokens. Usuários é dono dos perfis. Cada serviço é dono exclusivo do seu banco; Gateway não acessa nenhum banco.
4. Nenhum serviço pode considerar autorização comprovada apenas porque a requisição atravessou o Gateway. Os serviços de destino continuam validando sua própria autenticação, autorização e regras.
5. A comunicação entre Identidade e Usuários para criar perfil é HTTP interno, feita pela Outbox da Identidade, sem transação distribuída nem consulta cruzada aos bancos.
6. O contrato de serviço existente é `POST /api/v1/usuarios`, com `IdentidadeId`, `Idempotency-Key` estável e JWT de serviço RS256 com escopo `perfis:criar`. Essa operação não é um endpoint de usuário final.
7. As rotas externas documentadas até agora são da Identidade: cadastro, autenticação, renovação/revogação de token e consulta segura de cadastro. Os caminhos e métodos constam na seção 5.
8. O JWT de serviço entre Identidade e Usuários não é o token de usuário final e não deve ser encaminhado pelo Gateway como mecanismo de autenticação externa.
9. Segredos e credenciais não podem ser versionados nem registrados; migrations não são aplicadas automaticamente na inicialização de serviços.
10. Nenhuma nova biblioteca, tecnologia ou infraestrutura além das tecnologias definidas é adotada por esta arquitetura.

## 4. Limites entre aplicações

| Aplicação | Responsabilidade | Não pertence ao Gateway |
|---|---|---|
| Gateway | Entrada HTTP externa, roteamento YARP e controles transversais que forem aprovados. | Cadastro, autenticação, emissão/renovação/revogação de tokens, regras de usuário, perfil, banco e integração Outbox. |
| Identidade | Cadastro e estado de identidade, validação de credenciais, JWT de usuário, refresh token e coordenação da criação de perfil. | Roteamento geral de tráfego externo. |
| Usuários | Perfil e dados cadastrais aprovados; cria perfil sob chamada autenticada da Identidade. | Autenticar credenciais ou emitir tokens de usuário; aceitar que o Gateway substitua sua autenticação. |

O Gateway somente encaminha uma requisição. A Identidade continua responsável por validar as credenciais e tokens que emite ou recebe nas rotas que os exigirem. Usuários continua responsável por validar o token de serviço e a autorização local em `POST /api/v1/usuarios`. Essa rota permanece fora do conjunto de rotas externas iniciais.

Não existem projetos ou camadas de Domínio, Aplicação, Infraestrutura, Repositório, Controller ou Service de negócio no Gateway inicial. YARP e a composição do host HTTP cumprem a função de proxy. Essa é uma exceção deliberada às convenções de arquitetura limpa das APIs de negócio: aplicá-las aqui acrescentaria camadas sem regras de negócio. Se um componente próprio de serviço vier a ser introduzido, a convenção de `try/catch` e log seguro para Services volta a ser aplicável; não se deve criar um Service apenas para satisfazer formalmente a convenção.

## 5. Rotas e contratos conhecidos

Os destinos, endereços, portas e nomes DNS não estão definidos. As rotas externas abaixo preservam os caminhos documentados, sem prefixos, reescrita de caminho ou parâmetros adicionais inventados.

| Serviço de destino | Método e caminho já documentados | Acesso na borda | Headers/credenciais documentados | Decisão de encaminhamento inicial |
|---|---|---|---|---|
| Identidade | `POST /api/v1/cadastros` | Externo; não há JWT de usuário preexistente documentado como requisito. | `Idempotency-Key` é obrigatório no contrato de cadastro. Não registrar nem alterar seu valor. | Encaminhar método/caminho/query/corpo/header. Remover `Location` da resposta: a controller usa `CreatedAtAction`/`AcceptedAtAction` e o upstream vê o Host interno; o corpo fornece identificador/estado. |
| Identidade | `GET /api/v1/cadastros/{identificadorIdentidade}/status` | Externo sem JWT de usuário; a própria Identidade autentica a consulta pelo segredo. | `X-Segredo-Consulta` é obrigatório para a consulta e nunca deve ir à URL ou a logs. | Encaminhar sem remover, registrar ou transformar o header; a Identidade valida segredo e aplica seus limites. |
| Identidade | `POST /api/v1/autenticacao` | Externo; operação de autenticação por credenciais. | O contrato não especifica aqui um header de autenticação de Gateway. | Encaminhar ao destino Identidade; não interpretar credenciais nem corpo. |
| Identidade | `POST /api/v1/autenticacao/renovar` | Externo; operação de renovação. | A arquitetura identifica token de renovação, mas não define um requisito de JWT de acesso para o Gateway. | Encaminhar ao destino Identidade; não ler, emitir ou renovar tokens. |
| Identidade | `POST /api/v1/autenticacao/revogar` | Externo; revogação da família de tokens de renovação. | Não foi definido requisito de JWT de acesso para o Gateway. | Encaminhar ao destino Identidade; a decisão de revogação permanece na Identidade. |
| Identidade | `GET /.well-known/jwks.json` | Endpoint sem autenticação descrito como público pela Identidade; a exposição de rede externa não está especificada. | `Cache-Control: public, max-age=60`; publica chaves públicas, nunca chave privada. | Decisão G1: não publicar pelo Gateway. Usuários continua buscando JWKS diretamente pelo endereço configurado na Identidade. |
| Usuários | `POST /api/v1/usuarios` | Interno, serviço-a-serviço; não é rota externa da primeira versão. | `Authorization: Bearer` com JWT de serviço RS256, `Idempotency-Key`, `Content-Type: application/json`; corpo somente `IdentidadeId`. | Não publicar/encaminhar por rota externa do Gateway. Identidade chama Usuários diretamente e Usuários valida token, emissor, audiência, cliente e escopo. |

“Público” neste documento significa que a chamada externa não depende de um JWT de usuário já emitido. Não significa operação anônima sem proteção: cadastro usa idempotência; consulta usa segredo separado e limites no serviço; autenticação valida credenciais; renovação/revogação recebem os tokens conforme contratos da Identidade. Não se atribui ao Gateway autenticação, autorização, rate limit ou política que não esteja aprovada.

Não encaminhar rotas candidatas de consulta/atualização de Usuários: estão fora do escopo inicial e não têm contrato final nem política de autenticação de usuário final. Não inventar rotas de Gateway para saúde, administração, prontidão, métricas ou documentação.

### 5.1 Avaliação do JWKS

- A Identidade documenta `GET /.well-known/jwks.json` como endpoint público que não exige autenticação para obter chaves. Ele publica chaves públicas para JWT de serviço e também para tokens de acesso; “público” não especifica se o endereço deve ser acessível pela Internet ou publicado pelo Gateway.
- O único consumidor remoto explicitamente identificado nos documentos consultados é a API de Usuários, que busca o JWKS por endereço configurado externamente (`Usuarios__Autenticacao__Jwks__Endereco`) para validar o JWT de serviço da Identidade. Não há API/consumidor externo de validação dos tokens de acesso documentado. O fluxo de Usuários é interno e direto; nenhum documento exige que essa chamada atravesse o Gateway.
- Não foi encontrado consumidor externo/terceiro documentado. Não se presume que clientes móveis, web ou outros sistemas precisem obter as chaves por meio do Gateway.
- Portanto, não há necessidade demonstrada de expor JWKS pelo Gateway para suportar a integração inicial Identidade→Usuários. A decisão é manter o acesso por endereço interno e não criar rota no Gateway.
- **Risco de expor pelo Gateway:** as chaves são públicas, então a exposição não revela a chave privada nem autentica o solicitante; ainda assim amplia a superfície e o tráfego público, torna a disponibilidade do JWKS dependente da borda e publica a descoberta/rotação de chaves para consumidores não identificados. Não há benefício externo documentado que justifique esse custo.
- **Risco de não expor pelo Gateway:** um consumidor externo futuro que precise validar JWT não poderá buscar o JWKS por essa entrada; terá de receber uma URL/distribuição acordada ou uma rota aprovada. Como nenhum consumidor assim está documentado, isso não bloqueia a primeira versão.
- **Decisão G1 tomada nesta implementação:** não publicar JWKS no Gateway. A documentação chama o endpoint de público no sentido de não exigir autenticação, mas não declara público de Internet nem identifica consumidor externo. A decisão poderá ser revista se surgir consumidor documentado.

## 6. Rotas, clusters e configuração YARP

YARP carrega configuração por `IConfiguration`; usando a configuração padrão, os segmentos são `ReverseProxy:Routes` e `ReverseProxy:Clusters`. A chave da entrada em `Routes` identifica a rota (`RouteId`); a entrada deve referenciar `ClusterId` e conter `Match`. `Match.Path` aceita templates de rota ASP.NET Core e `Match.Methods` restringe métodos. `Methods` é opcional no YARP e sua omissão permite qualquer método, portanto toda rota externa deste projeto deve declarar explicitamente os métodos aprovados. Clusters contêm destinos e opções de transporte. Não se presume uma lista de destinos ou balanceamento sem decisão de implantação.

Requisitos de implementação:

- Usar `LoadFromConfig` com a seção `ReverseProxy` como fonte de configuração padrão do ASP.NET Core. Não criar provedor dinâmico ou serviço de descoberta sem necessidade. YARP também aceita configuração em memória para testes sem acrescentar rotas de teste à configuração de produção.
- Não embutir host, porta, DNS de cluster, credenciais ou endereço de ambiente no código. Endereços por ambiente serão configuração externa.
- Restringir `Match.Path` e declarar `Match.Methods` para cada rota aprovada; não usar rota curinga ou caminho mais amplo que os contratos e não depender da omissão de método.
- YARP encaminha o caminho correspondente e a query string sem reescrita quando nenhuma transformação é configurada. Não adicionar transforms de caminho, prefixos ou query. Testar o URI efetivamente recebido pelo serviço de destino simulado.
- YARP copia headers de resposta por padrão. Exceção deliberada e limitada: remover `Location` na rota `POST /api/v1/cadastros`, pois a implementação atual da Identidade responde por `CreatedAtAction`/`AcceptedAtAction` enquanto o host do upstream é interno. O status e o corpo são preservados; a resposta de cadastro já contém identificador/estado/segredo e o contrato externo não exige `Location`. Teste comprova que o host interno não vaza.
- YARP aplica transforms padrão: substitui o `Host` de entrada pelo host do destino e produz `X-Forwarded-For`, `X-Forwarded-Proto`, `X-Forwarded-Host` e `X-Forwarded-Prefix`. Não adicionar transforms customizados sem contrato. Se o Gateway estiver atrás de outro proxy, só processar headers encaminhados recebidos de peers/rede explicitamente confiáveis; não confiar em valores fornecidos diretamente pelo cliente.
- Cabeçalhos HTTP necessários ao contrato devem ser verificados individualmente no teste de proxy. Não assumir que todos os cabeçalhos são preservados: cabeçalhos hop-by-hop são tratados pelo proxy/HTTP e não devem ser copiados como cabeçalhos de aplicação.
- Nos ambientes em que rotas sejam esperadas, configuração ausente/inválida ou cluster requerido sem destino deve ser reportado explicitamente e não pode ser substituído por destino/fallback silencioso. Confirmar o comportamento real de validação do YARP na versão selecionada e só adicionar validação própria se os testes mostrarem que é necessária. O esqueleto inicial sem rotas é intencional e válido.
- Evitar duplicação de rotas em arquivos por ambiente: manter a topologia aprovada e externalizar endereços/valores variáveis. A fonte de configuração e estratégia de sobrescrita por ambiente ainda dependem de aprovação (seção 13).

## 7. Autenticação, autorização e JWT

### 7.1 Primeira versão

Os documentos não definem rota externa de Usuários que aceite JWT de usuário final, nem determinam que o Gateway valide JWT antes de encaminhar. A decisão G2 é **não implementar validação JWT, emissão de token, autenticação de serviço ou autorização no Gateway** para as rotas atuais. A Identidade e Usuários mantêm suas próprias verificações.

As rotas públicas documentadas da Identidade chegam ao próprio serviço, que permanece responsável por seus requisitos de credenciais, segredo de consulta, renovação/revogação e limites. O Gateway não adiciona requisitos de `Authorization`, claims, escopos ou cabeçalhos que não constem dos contratos.

Se futuramente for acordado encaminhar uma rota que exija JWT de usuário, o serviço de destino continua a validar assinatura, emissor, audiência, validade e autorização próprias. O Gateway pode vir a validar uma política de borda somente após decisão bilateral; mesmo nesse caso, sucesso no Gateway não substitui a validação do destino. Não alterar nem remover `Authorization: Bearer` sem contrato. Nunca copiar o JWT de serviço emitido pela Identidade para uma chamada externa.

### 7.2 Proteção dos serviços

Usuários não deve ficar acessível externamente pelo cluster inicial do Gateway. A Identidade chama `POST /api/v1/usuarios` diretamente pela integração interna existente; Usuários sempre valida o JWT de serviço RS256, `iss`, `aud`, `sub` permitido e `scope=perfis:criar`. A topologia deve evitar que alcançar o serviço pela rede interna seja tratado como autorização suficiente.

## 8. Erros, timeout e resiliência

- O Gateway deve distinguir falha de conexão, timeout e serviço de destino indisponível, devolver falha HTTP em vez de resposta com sucesso, e não revelar exceção, DNS, endereço interno, stack trace ou configuração ao cliente. A forma exata do corpo de erro e mapeamento uniforme entre versões YARP/.NET não está contratada.
- O YARP oferece `ClusterConfig.HttpRequest.ActivityTimeout` como limite de atividade HTTP por cluster. Esta versão configura 60 segundos para o cluster Identidade, substituíveis por ambiente; não é timeout por rota nem limite rígido de duração total. O valor considera as tentativas síncronas documentadas na Identidade e deve ser revisto com métricas de operação.
- Não repetir automaticamente requisições na primeira versão. Em particular, `POST` de cadastro, autenticação, renovação e revogação podem ter efeitos e seus contratos não autorizam repetição transparente no Gateway. Idempotência do cadastro é aplicada pela Identidade e a repetição interna do perfil pertence à Outbox/Identidade.
- Não adicionar circuit breaker, biblioteca de repetição, bulkhead, limitação de taxa distribuída ou pacote de resiliência sem necessidade, compatibilidade confirmada e aprovação. Primeiro monitorar falhas reais e usar o comportamento de falha do proxy sem repetição automática.
- Indisponibilidade de Identidade não torna o processo Gateway indisponível para todas as rotas, caso rotas adicionais sejam aprovadas no futuro; no escopo atual a resposta deve indicar claramente que o serviço de destino não atendeu, sem mascarar a falha.
- Não alterar status transitórios/permanentes do contrato Identidade→Usuários. Respostas `401`/`403` no fluxo interno permanecem conforme a classificação atual da Identidade; a Outbox não passa pelo Gateway.

## 9. Cabeçalhos, correlação e logs

### Headers

Preservar os headers necessários dos contratos documentados, sem expor valores em logs:

- `Idempotency-Key` no cadastro de Identidade e na chamada interna de Identidade para Usuários (esta última não atravessa Gateway).
- `X-Segredo-Consulta` na consulta de estado; nunca colocá-lo em URL, log, métrica, trace ou mensagem de erro.
- `Authorization: Bearer` quando vier a ser exigido por contrato de rota; a existência de header não autoriza o Gateway a aceitar a requisição em lugar do serviço.
- `Content-Type` e demais cabeçalhos HTTP necessários ao transporte; `Retry-After` recebido do destino não deve ser descartado sem motivo contratual.

Não criar `X-Correlation-ID`, cabeçalho de identificador de requisição, claim, scope ou cabeçalho de serviço. A decisão G7 usa o contexto W3C/Activity padrão; teste automatizado confirmou que o trace ID é propagado no `traceparent` de saída, sem usá-lo para autenticação ou autorização.

O YARP também aplica por padrão os transforms de `X-Forwarded-*` descritos na seção 6. Esses headers são metadados de encaminhamento, não prova de identidade nem autorização. A configuração de ASP.NET Core para confiar em proxies recebidos deve limitar-se a proxies/redes conhecidos; não habilitar confiança indiscriminada. Testes de segurança devem enviar valores forjados pelo cliente e provar que não são aceitos como endereço original confiável.

### Logs e observabilidade

- Mensagens em português e no padrão `[NomeArquivo.NomeMetodo] Mensagem relevante.`. Para middlewares/frameworks sem método de negócio próprio, aplicar o formato nos logs escritos pela aplicação; não alterar mensagens internas da biblioteca.
- Registrar eventos operacionais mínimos: serviço/cluster lógico, método, rota sem valores sensíveis, status, duração e resultado de encaminhamento. Não registrar corpo, query sensível, `Authorization`, tokens, senha, `X-Segredo-Consulta`, chaves ou valor integral de `Idempotency-Key`.
- Redigir/omitir dados sensíveis também de logs automáticos de requisição, rastreamento distribuído, métricas, exceções e logs de desenvolvimento.
- Usar níveis adequados; falhas do serviço de destino são observáveis sem registrar credenciais nem transformar erro esperado em falha silenciosa.
- Esta versão não cria endpoint de métricas nem exporter. Quando houver coletor/plataforma aprovados, métricas devem evitar IDs de identidade, tokens e rótulos de alta cardinalidade; OpenTelemetry/Jaeger continua evolução futura, não dependência inicial.

## 10. Health checks

Gateway não possui banco. A verificação de vitalidade representa somente se o processo está ativo. A verificação de prontidão indica se a aplicação e a configuração de rotas/cluster são utilizáveis; não chama Identidade ou Usuários como prova de saúde, para evitar indisponibilidade em cascata e reinícios causados por dependência remota. A decisão G8 usa `/health/live` e `/health/ready`, alinhados aos caminhos dos serviços.

Os caminhos próprios escolhidos para o Gateway são `/health/live` e `/health/ready`. Eles retornam somente estado genérico. YARP permite verificações de saúde de destinos por cluster, mas não foram habilitadas: a prontidão do Gateway não é condicionada à disponibilidade da Identidade ou Usuários. Não aplicar migrations nem executar verificações de banco inexistente.

## 11. Segurança de transporte e configuração externa

- TLS deve proteger o tráfego externo. O uso de HTTPS entre Gateway e cada serviço, certificados, terminação de TLS e eventual mTLS dependem da topologia e de decisão de implantação; não assumir que rede interna é autorização.
- Identidade documenta HTTPS para sua integração com Usuários fora de `Development`, com exceção local explícita; isso é responsabilidade da integração da Identidade e não configura o transporte do Gateway.
- Destinos YARP, portas, ambiente, limites, hosts aceitos, certificados e opções de proxy são externos por ambiente. Segredos nunca ficam em appsettings versionado, código, imagem Docker, ConfigMap ou manifestos.
- Validar a configuração no início e falhar explicitamente diante de destino inválido/inseguro. Endereços com usuário/senha embutidos não devem ser usados.
- Os serviços de destino continuam aplicando controles de host/proxy confiável apropriados; o `X-Forwarded-For` que YARP gera não é, por si só, autenticação. Definir e configurar os proxies confiáveis na borda ASP.NET Core e alinhar com os destinos; não aceitar cadeia de forwarded headers forjada por cliente. A lista de proxies confiáveis e o modelo de terminação precisam ser definidos no deployment.
- Gateway não guarda tokens ou credenciais e não usa segredo compartilhado para autorizar serviços nesta versão.

## 12. Docker e Kubernetes

Gateway tem Dockerfile, ambiente local e recursos Kubernetes próprios, independentes dos projetos e bancos dos serviços. Não iniciar ou empacotar Identidade/Usuários como parte da mesma aplicação. O Compose inicia somente Gateway. O manifesto desta versão cria Deployment e Service `ClusterIP` internos, sem Ingress nem exposição externa; o destino default e namespace precisam ser revistos no ambiente alvo.

Docker/Kubernetes consomem configuração externa de rotas/destinos; imagens são reproduzíveis, executadas com privilégio mínimo e sem segredos. Nenhuma migration se aplica ao Gateway. Ingress, domínio público, terminação TLS, ranges dos proxies confiáveis, recursos finais e mecanismo de Secrets são responsabilidade do ambiente e não foram provisionados/validados nesta execução.

## 13. Decisões da implementação autorizada

As decisões G1–G10 foram tomadas conforme a solicitação e registradas com alternativas, riscos, impactos e reversibilidade em [DECISOES_TOMADAS_IMPLEMENTACAO_1.md](./DECISOES_TOMADAS_IMPLEMENTACAO_1.md). Resumo:

| ID | Tema | Decisão adotada | Condição/limite operacional |
|---|---|---|---|
| G1 | Rotas externas/JWKS | Cinco rotas de negócio da Identidade; JWKS não publicado. | Tomada conforme solicitação; revisão futura se surgir consumidor externo documentado. |
| G2 | JWT na borda | Não validar nem exigir JWT nas rotas atuais; serviços mantêm seus controles. | Tomada conforme solicitação. |
| G3 | Rotas protegidas futuras | Fora de escopo; serviço de destino continua autorizando. | Tomada conforme solicitação; requer nova decisão/contrato para nova rota. |
| G4 | Configuração | `IConfiguration`, `ReverseProxy:Routes`/`Clusters`; endereços de destino externos por ambiente. | Tomada; valores reais de Ingress/namespace ainda são do ambiente. |
| G5 | Timeouts/falhas | 60 s de `ActivityTimeout` no cluster da Identidade; sem repetição automática; erro sanitizado. | Tomada tecnicamente; valor pode ser revisto com dados de operação. |
| G6 | TLS/proxies | Filtragem de host; cabeçalhos encaminhados somente de proxies CIDR/IP explícitos; TLS externo termina na infraestrutura ainda não provisionada. | Tomada; TLS Gateway→Identidade não está disponível no Service Kubernetes atual (HTTP interno) e é pendência de implantação/serviço. |
| G7 | Correlação | Sem cabeçalho próprio; contexto W3C padrão. | Tomada; propagação validada nos testes automatizados. |
| G8 | Saúde | `/health/live` e `/health/ready` locais, sem dependências externas. | Tomada; rotas e resposta genérica documentadas. |
| G9 | Docker/Kubernetes | Dockerfile/Compose independentes e Deployment/Service ClusterIP, sem Ingress e sem aplicar em cluster. | Tomada; URLs de produção, namespace, recursos e TLS permanecem configuração operacional. |
| G10 | YARP | `Yarp.ReverseProxy` 2.3.0, estável e compatível com .NET 10. | Tomada; restore/build e auditoria NuGet sem vulnerabilidades, registrados no plano. |

## 14. Funcionalidades da primeira versão, fora de escopo e dependências

### Implementadas nesta versão

- Host ASP.NET Core .NET 10 e YARP independente.
- Cinco rotas estritas dos endpoints externos documentados da Identidade, com destino por ambiente e sem rewrite; JWKS e API interna de Usuários não publicados.
- Encaminhamento transparente de método, caminho, query string, corpo e cabeçalhos contratuais; exceção: omitir o `Location` interno na resposta de cadastro. Segredos não são registrados.
- Tratamento explícito de falha/timeout e controles básicos de observabilidade e saúde que forem aprovados.
- Testes de configuração e encaminhamento, Docker/ambiente local e preparação Kubernetes em etapas separadas.

### Fora do escopo inicial

- Implementar serviços de identidade/perfil, regras de domínio, armazenamento ou acesso a banco.
- Expor `POST /api/v1/usuarios` externamente, nem encaminhar chamadas internas da Outbox pelo Gateway.
- Emissão, renovação, revogação ou validação obrigatória de JWT no Gateway; autenticação/autorização de usuário final no Gateway.
- Consultas/atualizações futuras de perfil, limitação de taxa distribuída, cache de respostas, circuit breaker, repetição automática, WAF, service mesh, mTLS, descoberta dinâmica ou broker.
- Rotas de administração, health, métricas e Swagger não documentadas para o Gateway.

### Dependências de outros serviços

- Identidade precisa manter os caminhos, métodos, cabeçalhos, códigos e requisitos documentados e disponibilizar destino alcançável por ambiente. Cadastro e autenticação dependem da API de Identidade funcionando.
- Os contratos documentados de cadastro e autenticação não especificam todos os schemas de request/response nem detalhes de limites por endpoint. Gateway os encaminha sem interpretá-los; OpenAPI/contratos completos são dependência para testes de compatibilidade de payload.
- Usuários está implementado no workspace e seu container local estava saudável. O contrato `POST /api/v1/usuarios` exige JWT de serviço e `Idempotency-Key`; não é rota externa do Gateway.
- O código de Identidade constrói a URL de Usuários diretamente de `Usuarios__EnderecoBase` e chama `/api/v1/usuarios`, sem usar Gateway. Usuários obtém JWKS pela configuração externa `AutenticacaoServico__EnderecoJwks`; nenhuma alteração de contrato é necessária para as rotas externas do Gateway.
- P1–P9 estão resolvidas nos documentos e decisões atuais de Usuários; nenhuma dessas decisões é dependência do Gateway.

## 15. Questões técnicas e riscos ainda abertos

1. `CONTEXTO_PROJETO.md` ainda usa `Intermediario`; o nome/diretório atual é `Gateway`. O contexto compartilhado não foi alterado e precisa ser atualizado separadamente.
2. Identidade Kubernetes só expõe HTTP interno; o tráfego do Gateway até esse Service não será criptografado nesta implantação de referência. Não há Ingress/TLS disponível, portanto não publicar externamente nem declarar pronto para produção.
3. A API de Identidade não estava executando no ambiente; não foi possível fazer teste real das cinco rotas pelo Gateway.
4. Usuários estava ativo e seus GETs reais de saúde responderam 200; nenhum POST de criação real foi enviado por exigir JWT de serviço e modificar dados.
5. Há divergência nos documentos de Identidade sobre prontidão: `DECISOES_TOMADAS_PELO_LUNA_NA_IMPLEMENTACAO.md` descreve endpoints de saúde sem consulta ao banco durante inicialização/prontidão, enquanto `ARQUITETURA.md` e `OPERACAO_CONTAINER_KUBERNETES.md` descrevem `/health/ready` verificando conectividade e migrations pendentes. Não é bloqueador para a saúde do Gateway, que não consulta serviços de destino.

## 16. Convenções de código aplicáveis e exceções

- Identificadores próprios em português; documentação e mensagens em pt-BR.
- Logs criados pela aplicação seguem `[NomeArquivo.NomeMetodo] Mensagem relevante.` e nunca incluem tokens, credenciais, senha, segredo de consulta, conteúdo sensível ou chave idempotente integral.
- O método `InvokeAsync` do middleware de observabilidade permanece em inglês porque ASP.NET Core exige esse nome convencional para descobrir middleware; não é identificador de negócio.
- O Gateway não tem camada Service no escopo inicial; portanto, a regra de que toda Service usa `try/catch` não se aplica a componentes inexistentes. Erros de middleware YARP e falhas de transporte devem permanecer visíveis, ser registrados com segurança e resultar em falha HTTP, sem captura genérica que esconda a causa.
- Não há Controller porque não há endpoint de negócio do Gateway. A camada HTTP é o host/proxy; adicionar Controller para rotas YARP não é necessário.
- Não há Repository, DbContext ou acesso ao banco. A regra de acesso por Repository é irrelevante ao Gateway e não justifica criar persistência.
- Se decisão futura introduzir qualquer endpoint próprio ou lógica de negócio, reavaliar explicitamente as convenções e arquitetura antes de implementá-la.

## 17. Critério de mudança arquitetural

Uma alteração de contrato, rota externa, política JWT, header, política de repetição, dependência técnica, destino interno, endpoint de saúde ou exposição de serviço requer atualização coordenada desta arquitetura e dos contratos afetados antes do código. As decisões atuais e seus limites estão em [DECISOES_TOMADAS_IMPLEMENTACAO_1.md](./DECISOES_TOMADAS_IMPLEMENTACAO_1.md); evidências e resultado estão em [PLANO_IMPLEMENTACAO_1.md](./PLANO_IMPLEMENTACAO_1.md).

## 18. Referências técnicas YARP verificadas

- [YARP Configuration Files — Microsoft Learn (.NET 10)](https://learn.microsoft.com/aspnet/core/fundamentals/servers/yarp/config-files?view=aspnetcore-10.0): configuração via `IConfiguration`; seções Routes/Clusters; `Match.Path`, `Match.Methods` e destinos; `Methods` omitido permite todos os métodos; suporte a configuração em memória.
- [Get started with YARP — Microsoft Learn (.NET 10)](https://learn.microsoft.com/aspnet/core/fundamentals/servers/yarp/getting-started?view=aspnetcore-10.0): documenta YARP 2.3.0 ou posterior e que YARP 2.3.0 suporta .NET 8 ou posterior, compatível com o target .NET 10 do projeto.
- [YARP Request and Response Transforms — Microsoft Learn (.NET 10)](https://learn.microsoft.com/aspnet/core/fundamentals/servers/yarp/transforms?view=aspnetcore-10.0): documenta transforms padrão de Host e `X-Forwarded-*`; a ação X-Forwarded padrão é `Set`, que substitui valores recebidos, e as demais ações podem ser controladas por configuração.

A compatibilidade geral .NET 10 foi confirmada para YARP 2.3.0. A versão estável é fixada na implementação; restauração, build, testes e auditoria de vulnerabilidade da solução Gateway constam no plano atualizado.
