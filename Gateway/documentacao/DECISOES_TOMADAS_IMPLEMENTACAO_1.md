# Decisões Tomadas — Implementação 1 do Gateway

> Este registro acompanha a implementação autorizada do Gateway. As decisões abaixo refletem os contratos e artefatos atuais verificados e a autorização explícita desta execução. Uma decisão técnica aqui não altera nem aprova mudanças nos microsserviços.

## Resumo dos portões G1–G10

| Portão | Decisão nesta implementação | Registro |
|---|---|---|
| G1 — rotas/JWKS | Publicar somente as cinco rotas externas da Identidade; não expor JWKS nem `POST /api/v1/usuarios`. | D001 |
| G2 — autenticação de borda | Não exigir nem validar JWT no Gateway para as cinco rotas atuais. Os serviços mantêm suas verificações. | D002 |
| G3 — rotas protegidas futuras | Não implementar. A autorização continuará no serviço de destino; nova rota requer contrato e revisão. | D003 |
| G4 — configuração | YARP `ReverseProxy:Routes`/`Clusters` via `IConfiguration`; destinos externos por ambiente; testes usam destino efêmero. | D004 |
| G5 — tempo/falhas | `ActivityTimeout` de 60 s no cluster da Identidade; nenhuma repetição automática; erros de proxy sem detalhes internos. | D005 |
| G6 — transporte/proxies | Restringir hosts; confiar em forwarded headers somente de IP/CIDR configurados; Ingress/TLS externo permanece não provisionado. O Service real da Identidade no Kubernetes é HTTP interno. | D006 |
| G7 — correlação | Não criar header próprio; testar propagação W3C/Activity padrão do ASP.NET Core/YARP. | D007 |
| G8 — saúde | `/health/live` e `/health/ready` locais, sem verificar serviços remotos ou banco. | D008 |
| G9 — Docker/Kubernetes | Imagem multi-stage e manifesto próprio; Service interno `ClusterIP`; não aplicar recursos a cluster. | D009 |
| G10 — YARP | `Yarp.ReverseProxy` 2.3.0, última versão estável publicada no índice NuGet consultado e suportada em .NET 8+, portanto compatível com .NET 10; a auditoria NuGet da solução Gateway será registrada ao final. | D010 |

## D001 — Publicar apenas as cinco rotas externas da Identidade; JWKS e Usuários permanecem internos

- **Etapas relacionadas:** 4, 5, 9, 12.
- **Problema:** selecionar rotas públicas sem expor endpoints de serviço ou inventar consumidores de JWKS.
- **Alternativas:** (a) publicar cinco rotas de negócio da Identidade e nenhum endpoint interno; (b) publicar também JWKS por ser descrito como endpoint público; (c) publicar todas as rotas do serviço.
- **Decisão adotada:** configurar somente `POST /api/v1/cadastros`, `GET /api/v1/cadastros/{identificadorIdentidade:guid}/status`, `POST /api/v1/autenticacao`, `POST /api/v1/autenticacao/renovar` e `POST /api/v1/autenticacao/revogar`. JWKS e `POST /api/v1/usuarios` não têm rotas/cluster externos.
- **Justificativa:** a Identidade declara seu JWKS sem autenticação, porém o único consumidor remoto documentado para validação do JWT de serviço é Usuários; Usuários busca o endereço externo configurado na Identidade e a chamada Outbox→Usuários é direta. Nenhum consumidor externo de JWKS foi documentado. O usuário instruiu expressamente a não expor JWKS nesta versão.
- **Benefícios/riscos:** minimiza a superfície exposta e mantém separada a autenticação serviço-a-serviço. Um consumidor externo futuro que precise validar JWT terá de receber um endpoint/distribuição aprovado; adicioná-lo depois exige mudança de rota e revisão de exposição.
- **Arquivos/componentes afetados:** rotas YARP, testes de roteamento, manifesto/documentação do Gateway; nenhum arquivo Identity/Users.
- **Impactos:** segurança: nenhuma publicação de chave ou API interna; operação: endereço interno do JWKS continua independente; desempenho: sem tráfego público de chaves; manutenção: nova exposição exige decisão explícita.
- **Reversibilidade:** simples adicionar futuramente rota JWKS aprovada, com testes de cache/headers e consumidores identificados; remover rota depois de clientes dependerem dela requer coordenação.

## D002 — Não validar nem exigir JWT no Gateway para as rotas atuais

- **Etapas relacionadas:** 5 e 9.
- **Problema:** responsabilidades de autenticação na borda versus serviços.
- **Alternativas:** exigir JWT de acesso em todas as rotas; validar no Gateway e confiar na decisão; ou encaminhar sem política JWT de borda e deixar a Identidade aplicar o contrato de cada endpoint.
- **Decisão adotada:** terceira alternativa. O Gateway não emite, valida nem exige JWT para os cinco endpoints. Não remove nem modifica credenciais/corpos/headers; os serviços continuam responsáveis pelas verificações próprias.
- **Justificativa:** cadastro, autenticação e consulta segura têm contratos diferentes; o cadastro/autenticação são operações iniciais sem JWT de usuário já emitido. A Identidade é a autoridade de identidade e aplica idempotência, segredo, validação de credenciais e quotas. O Gateway não é autorização.
- **Benefícios/riscos:** evita quebrar fluxo de cadastro/login e duplicar validações; significa que exposição externa das rotas depende de TLS/controles de borda operacionais. O Gateway não é uma barreira de autorização adicional.
- **Afetados:** nenhuma política JWT ou pacote de autenticação do Gateway; testes comprovam encaminhamento sem credencial de borda.
- **Impactos:** segurança: os destinos continuam obrigados a validar; operação: ingress/firewall precisa ser definido antes de publicar; desempenho: sem chamada JWKS ou validação adicional; manutenção: política por rota pode ser introduzida somente com contrato futuro.
- **Reversibilidade:** mudança futura por rota, com acordo dos serviços e clientes; impor JWT global agora quebraria os endpoints documentados.

## D003 — Rotas protegidas futuras ficam fora do escopo

- **Etapas relacionadas:** 5, 12.
- **Problema:** não existe contrato de rota externa de Usuários para JWT de usuário final nesta versão.
- **Alternativas:** antecipar autenticação/autorização de perfil no Gateway; ou adiar até existir rota e política contratadas.
- **Decisão adotada:** adiar. Se uma rota protegida for criada no futuro, o serviço de destino valida JWT, emissor, audiência, validade e autorização. Gateway não é fonte única de autorização.
- **Justificativa:** não há claim, scope ou endpoint de Usuários externo acordado para encaminhar.
- **Benefícios/riscos:** evita inventar contrato e código sem consumidor; qualquer funcionalidade futura exige nova decisão e testes bilaterais.
- **Afetados:** nenhum pacote JWT ou middleware de autorização de borda.
- **Impactos:** segurança: destino segue responsável; operação/desempenho/manutenção: nenhuma dependência de chaves JWKS na borda.
- **Reversibilidade:** extensível sem migração de dados; requer contrato novo.

## D004 — YARP padrão e destinos externos à aplicação

- **Etapas relacionadas:** 1–4, 10–11.
- **Problema:** separar topologia estável de endereços que mudam entre desenvolvimento, teste e Kubernetes.
- **Alternativas:** provedor dinâmico/customizado; codificar destino; usar `IConfiguration` com seções nativas YARP e valores de destino por ambiente.
- **Decisão adotada:** usar `AddReverseProxy().LoadFromConfig(...GetSection("ReverseProxy"))`; rotas e cluster em configuração versionada, endereço do cluster sobreposto por appsettings de Development ou variável de ambiente Kubernetes. Testes substituem o destino com configuração efêmera.
- **Justificativa:** é o mecanismo oficial do YARP, suporta as abstrações do host e não requer descoberta/banco/cache.
- **Benefícios/riscos:** simples e testável; configurar ambiente sem destino obrigatório falha na validação de inicialização. A configuração local usa a porta de desenvolvimento da Identidade observada no launch profile.
- **Afetados:** `appsettings.json`, `appsettings.Development.json`, `Program.cs`, Compose e ConfigMap.
- **Impactos:** segurança: rejeitar URI com credenciais; operação: injetar destino correto por ambiente; desempenho: sem consulta a discovery; manutenção: estrutura padrão do YARP.
- **Reversibilidade:** valores podem migrar para outro `IConfiguration` provider sem reescrever rotas; provedor dinâmico exige decisão/justificativa.

## D005 — Timeout de atividade YARP de 60 segundos e sem repetição

- **Etapas relacionadas:** 6, 9, 10–12.
- **Problema:** limites para tráfego externo, especialmente cadastro que pode esperar chamadas síncronas da Outbox.
- **Alternativas:** padrão de 2 min do YARP; timeout baixo alinhado a uma chamada; valor de 60 s sem repetição automática; adicionar políticas de resiliência/repetição.
- **Decisão adotada:** configurar `Clusters:identidade:HttpRequest:ActivityTimeout` para 60 segundos, configurável pelo ambiente. Nenhuma repetição automática ou circuit breaker. A configuração é por cluster, não por rota.
- **Justificativa:** a Identidade documenta timeout HTTP interno de 10 s por chamada e até duas tentativas síncronas; 60 s dá margem operacional para fluxo e transmissão sem duplicar efeitos. YARP define ActivityTimeout como limite de inatividade/atividade, não como SLA rígido de duração total.
- **Benefícios/riscos:** evita repetição de POST com efeito; conexão cliente pode permanecer aberta até o limite e timeout não equivale a deadline total. O valor não foi medido sob carga e deve ser revisto com métricas reais.
- **Afetados:** configuração YARP e testes de timeout.
- **Impactos:** segurança: sem fallback permissivo; operação: validar com o limite de tempo do Ingress; desempenho: requisições lentas ocupam conexão conforme a política; manutenção: um cluster compartilhado tem um único timeout.
- **Reversibilidade:** valor pode ser sobrescrito externamente e ajustado; qualquer retry futuro requer idempotência e contrato explícitos.

## D006 — Hosts explícitos, forwarded headers confiáveis e limitação TLS identificada

- **Etapas relacionadas:** 5, 10–11.
- **Problema:** evitar host spoofing e confiança em headers encaminhados, preparar implantação TLS sem inventar certificados.
- **Alternativas:** aceitar todo `X-Forwarded-*`; confiar em qualquer rede; processar somente peers configurados; inserir certificados/Ingress no Gateway.
- **Decisão adotada:** fora de Development/Test, exigir `AllowedHosts` específico e destino válido sem credenciais embutidas. ASP.NET Core só processa forwarded headers quando a lista `Proxies:EnderecosConfiaveis` contém IP/CIDR válido; usa limite de um salto e simetria. YARP usa o transform padrão `X-Forwarded` em modo `Set`, sobrescrevendo valores fornecidos pelo cliente. Não criar certificados nem Ingress.
- **Fato verificado que limita TLS:** o Service Kubernetes atual da Identidade publica `http` na porta 80; a imagem Kestrel escuta HTTP/8080. Não há listener TLS interno no artefato atual. O Gateway usará o endereço HTTP privado observado para esse Service no manifesto de referência, sem afirmar criptografia no salto Gateway→Identidade. Exposição TLS externa deve ser terminada em Ingress/edge provisionado separadamente; não há Ingress disponível nesta execução.
- **Benefícios/riscos:** não confia em forwarded headers arbitrários e mantém interoperabilidade com a topologia atual. Tráfego Gateway→Identidade por HTTP no cluster e ausência de terminação TLS configurada são limitações de segurança que impedem declarar deployment pronto para Internet/produção.
- **Afetados:** `Program.cs`, opções de cabeçalhos encaminhados, teste de falsificação, configuração e manifestos.
- **Impactos:** segurança: lista explícita e TLS externo pendente; operação: ranges confiáveis precisam vir do ambiente; desempenho: negligible; manutenção: endereços precisam acompanhar ingress/namespace.
- **Reversibilidade:** a lista de proxies confiáveis pode mudar por ambiente; habilitar TLS ao serviço de destino exige que Identidade disponibilize endpoint/certificado confiável e que a configuração seja alterada, sem mudar contrato HTTP.

## D007 — Usar contexto W3C padrão sem header de correlação próprio

- **Etapas relacionadas:** 7 e 9.
- **Problema:** diagnosticar uma chamada através do proxy sem inventar cabeçalho/claim.
- **Alternativas:** criar `X-Correlation-ID`; propagar `traceparent`/Activity padrão; não transmitir contexto.
- **Decisão adotada:** não criar `X-Correlation-ID`; manter instrumentação padrão do ASP.NET Core/YARP e testar propagação W3C quando Activity existe. Logs próprios não incluem path, query, corpo ou headers secretos.
- **Justificativa:** `traceparent` é padrão de tracing e não autorização; a plataforma cria Activity para requisições HTTP.
- **Benefícios/riscos:** sem novo contrato e compatível com instrumentação futura; trace recebido do cliente pode ser arbitrário e nunca é usado para segurança.
- **Afetados:** middleware de log e testes.
- **Impactos:** segurança: nenhum segredo em log; operação: correlação distribuída depende da plataforma; desempenho: sem pacote/exporter extra; manutenção: padrão nativo.
- **Reversibilidade:** exporter OpenTelemetry pode ser incluído futuramente sem mudar rotas.

## D008 — Health checks locais em `/health/live` e `/health/ready`

- **Etapas relacionadas:** 8, 10–11.
- **Problema:** orquestrador precisa avaliar o Gateway sem tornar disponibilidade de Identidade/Usuários uma condição para reiniciar Gateway.
- **Alternativas:** verificações dependentes de serviço de destino; só vitalidade; vitalidade e prontidão de processo/configuração local.
- **Decisão adotada:** usar os caminhos já adotados pelos microsserviços; liveness confirma processo; readiness confirma apenas configuração local de rotas/clusters/destino. Nenhum endpoint remoto ou banco é consultado; JSON contém somente estado genérico.
- **Justificativa:** Gateway é proxy sem DB. A falha de downstream deve resultar em falha da requisição roteada, não de probes/restart em cascata.
- **Benefícios/riscos:** disponibilidade independente; readiness não assegura saúde de upstream por decisão deliberada.
- **Afetados:** endpoints de saúde e manifestos.
- **Impactos:** segurança: resposta sem detalhes; operação: monitoração de upstream vem de métricas/requests; desempenho: local; manutenção: endpoint compatível com probes existentes.
- **Reversibilidade:** health response/codes podem evoluir sem mudar contratos de negócio.

## D009 — Contêiner próprio e Service Kubernetes privado

- **Etapas relacionadas:** 10–11.
- **Problema:** empacotar/validar Gateway sem iniciar banco ou serviços dependentes, sem publicar em cluster.
- **Alternativas:** Compose que sobe toda a plataforma; contêiner independente e Compose somente Gateway; Deployment/Service Kubernetes e Ingress público.
- **Decisão adotada:** imagem multiestágio .NET 10, usuário sem privilégio, Compose local somente Gateway com destino configurável, Deployment/Service `ClusterIP` sem Ingress. Nenhum manifesto será aplicado.
- **Justificativa:** mantém ciclo de vida e isolamento; não requer serviços no início. O Service/nome de namespace de Identidade observado serve como valor de exemplo externalizável para o namespace padrão.
- **Benefícios/riscos:** reproduzível e não público; sem Ingress, certs ou cluster, não constitui publicação externa nem valida TLS em implantação.
- **Afetados:** Dockerfile, Compose, ConfigMap, Deployment e Service.
- **Impactos:** segurança: sem valores secretos e Service interno; operação: Ingress permanece por ambiente; desempenho: imagem de execução pequena; manutenção: manifesto próprio.
- **Reversibilidade:** alterar imagem/recursos sem contratos HTTP; adicionar ingress exige aprovação operacional externa.

## D010 — YARP 2.3.0 e dependências de teste existentes no ecossistema

- **Etapas relacionadas:** 1–2 e validação.
- **Problema:** fixar versão estável compatível com .NET 10, sem pacote de repetição automática/exportação de telemetria.
- **Alternativas:** versão preview; estável 2.3.0; pacote de teste próprio já usado pelos microsserviços.
- **Decisão adotada:** pin `Yarp.ReverseProxy` 2.3.0 (última versão estável no índice NuGet consultado; Microsoft Learn declara suporte .NET 8+), `Microsoft.AspNetCore.Mvc.Testing` 10.0.16, `Microsoft.NET.Test.Sdk` 17.14.1 e xUnit 2.9.3/runner 3.1.4 conforme versões atuais dos projetos do workspace. Nenhum pacote de resiliência, tracing exporter ou container test.
- **Justificativa:** YARP é biblioteca .NET suportada no target .NET 10; alinhar ferramentas de teste reduz variação.
- **Benefícios/riscos:** dependência fixa e sem tecnologia adicional; build Release final teve zero warnings/erros, 16 testes passaram e a auditoria NuGet não encontrou pacotes vulneráveis. A imagem base não foi analisada por scanner de vulnerabilidade de contêiner.
- **Afetados:** csproj de runtime/teste.
- **Impactos:** segurança: dependências NuGet verificadas com `dotnet list package --vulnerable --include-transitive`; operação: restore NuGet; desempenho: pacote só no proxy/test runner; manutenção: atualizar deliberadamente.
- **Reversibilidade:** atualizar package reference e repetir suíte.

## D011 — Solução com um host de proxy e um projeto de testes

- **Etapas relacionadas:** 1–3, 9.
- **Problema:** estruturar uma aplicação que não contém regras de negócio nem banco.
- **Alternativas:** camadas Clean Architecture como APIs; um projeto web e um projeto de testes; YARP sem solution/test project.
- **Decisão adotada:** `Gateway.sln`, um `Gateway.API` e um `Gateway.API.Testes`. Não criar Domain/Application/Infrastructure/Repository/Controller/Service de negócio. Host web `Program.cs` e middleware mínimo são configuração técnica do proxy.
- **Justificativa:** não há lógica de negócio para justificar camadas; mantém solução curta e testável.
- **Benefícios/riscos:** reduz acoplamento/boilerplate; componentes transversais podem ficar no host até haver necessidade de separação real.
- **Afetados:** estrutura da solução e referências.
- **Impactos:** segurança/manutenção/desempenho: sem efeitos laterais, baixo custo; builds reproduzíveis.
- **Reversibilidade:** extrair componentes técnicos em projeto separado quando um caso concreto justificar.

## D012 — Registrar somente dados operacionais não sensíveis

- **Etapas relacionadas:** 7, 9.
- **Problema:** registrar encaminhamentos sem registrar caminho com identificador, query, corpo, token, `X-Segredo-Consulta` ou chave idempotente.
- **Alternativas:** registro HTTP automático de cabeçalhos/caminho/corpo; nenhum registro próprio; middleware com método/status/duração/ID de rastreamento sem URI.
- **Decisão adotada:** middleware registra método, status, duração e `Activity.TraceId`; falhas 5xx ficam em Warning, demais respostas em Information. Não registrar URL/caminho/query, cabeçalhos, corpos ou texto de exceção. Logs de framework HTTP/cabeçalhos não são habilitados em Information; nível de `Yarp` e `Microsoft.AspNetCore` é limitado para não emitir conteúdo de requisição.
- **Justificativa:** o caminho inclui GUID de identidade e cabeçalhos podem conter segredos; status/tempo/contexto bastam para diagnóstico inicial.
- **Benefícios/riscos:** menor risco de vazamento; menos detalhe para depuração, que deve vir de log seguro de status/cluster e métricas.
- **Afetados:** `MiddlewareRegistroRequisicoes.cs`, `Program.cs` e arquivos de configuração da aplicação.
- **Impactos:** segurança: mascaramento por omissão; operação: métricas básicas sem cardinalidade de ID; desempenho: custo baixo; manutenção: novos logs revisados.
- **Reversibilidade:** adicionar campos não sensíveis após análise de privacidade; nunca logar valores sensíveis em claro.

## D013 — Testes reais sem executar POST de criação de perfil

- **Etapas relacionadas:** 9, 12, 13.
- **Problema:** Usuários está implementado e contêiner real está ativo, mas POST altera dados de serviço e exige JWT RS256, cliente/emissor/audiência configurados; não há token/cenário de teste aprovado para criar dado real.
- **Alternativas:** invocar POST no serviço existente (cria perfil/registro), usar serviço HTTP de destino simulado, ou testar somente saúde e contratos estáticos reais.
- **Decisão adotada:** testes automatizados de encaminhamento usam serviço de destino local simulado; GET `/health/live` e `/health/ready` no contêiner Usuários existente (ambos 200) são testes básicos reais somente de leitura. Não enviar POST real nem tentar validar Identidade→Usuários ponta a ponta. A API de Identidade não está rodando localmente nesta execução.
- **Justificativa:** evita criar dados ou usar/gerar credenciais de serviço no ambiente compartilhado; serviço Users é diretamente configurado internamente pela Identidade, não pelo Gateway.
- **Benefícios/riscos:** sem efeitos colaterais nos serviços; integração real do contrato externo com Identidade e POST real de Usuários ficam não demonstrados.
- **Afetados:** testes, relatório e documentação de dependências.
- **Impactos:** segurança: sem token de serviço usado; operação: integração real requer ambiente efêmero controlado; desempenho: sem acesso DB real; manutenção: fixtures determinísticas.
- **Reversibilidade:** executar futuramente em ambiente de integração isolado, com dados descartáveis e autorização operacional, sem alterar os serviços.

## D014 — Endpoints de saúde não dependem de serviço remoto; nenhum health check ativo YARP

- **Etapas relacionadas:** 8–11.
- **Problema:** a documentação dos serviços diverge sobre prontidão e os serviços de destino podem indisponibilizar verificações.
- **Alternativas:** usar verificação ativa de serviço de destino; checar somente processo/rotas configuradas localmente; copiar prontidão que depende do banco dos serviços.
- **Decisão adotada:** sem verificações ativas/passivas YARP de serviço de destino. `/health/live` confere processo e `/health/ready` confere rotas/clusters/endereço sintaticamente válido sem conectar ao destino.
- **Justificativa:** Gateway não possui banco e disponibilidade do serviço de destino deve ser observada por requisições/monitoramento externo, não reinício do proxy.
- **Benefícios/riscos:** evita cascata; prontidão pode ficar saudável durante falha da Identidade por decisão de projeto.
- **Afetados:** Program, testes e probes Kubernetes.
- **Impactos:** segurança: resposta de saúde sem valores/configuração; operação: verificação local; desempenho: sem chamadas HTTP periódicas; manutenção: independente do esquema dos serviços.
- **Reversibilidade:** adicionar health de cluster futuramente somente com endpoint/código de resposta acordado e sem ligar a liveness.

**Convenção técnica:** o nome do método do middleware é `InvokeAsync`, conforme a descoberta obrigatória do ASP.NET Core; a mensagem usa esse nome no prefixo, exceção documentada à regra de identificadores em português.

## D015 — Validar a lista exata de rotas e métodos na inicialização e readiness

- **Etapas relacionadas:** 3–5, 8–9.
- **Problema:** configuração YARP recarregável poderia, por erro operacional, expor endpoint interno ou método não aprovado.
- **Alternativas:** revisão manual de `appsettings`; permitir rota ampla e confiar somente no cluster; validar IDs, paths, métodos, política anônima, cluster e destino no startup e na readiness.
- **Decisão adotada:** inicialização exige exatamente cinco IDs de rota, seus paths/métodos aprovados, cluster `identidade` e `AuthorizationPolicy=Anonymous`. Readiness valida novamente o conjunto efetivo via `IProxyConfigProvider`.
- **Justificativa:** YARP permite qualquer método quando `Match.Methods` é omitido; regras explícitas e conjunto fechado evitam rota catch-all ou mudança acidental.
- **Benefícios/riscos:** detecta deriva de configuração; adição de nova rota exige nova decisão e atualização coordenada.
- **Afetados:** `RotasGateway.cs`, `ValidadorConfiguracaoGateway.cs`, `VerificacaoConfiguracaoProxy.cs`, configuração YARP e testes.
- **Impactos:** segurança: reduz risco de exposição indevida; operação: config incorreta impede inicialização/readiness; desempenho: validação local pequena; manutenção: a lista central permanece alinhada aos contratos.
- **Reversibilidade:** adicionar rota futura após aprovação, expandindo lista/configuração/testes; remover a validação reduz proteção contra deriva.

## D016 — Usar o transform YARP `X-Forwarded: Set`

- **Etapas relacionadas:** 5, 7 e 9.
- **Problema:** evitar que `X-Forwarded-*` enviado pelo cliente seja tratado como origem confiável.
- **Alternativas:** Append; remover todos os headers; usar transform padrão Set e só processar entrada de proxies explicitamente confiáveis.
- **Decisão adotada:** cada rota declara `X-Forwarded: Set`. ASP.NET Core processa `X-Forwarded-For` e `X-Forwarded-Proto` somente quando `Proxies:EnderecosConfiaveis` contém IP/CIDR válidos; se a lista está vazia, o middleware não roda e YARP substitui valores fornecidos pelo cliente.
- **Justificativa:** Microsoft Learn documenta Set como ação de transform disponível/padrão e a lista explícita limita trust boundary.
- **Benefícios/riscos:** reduz spoofing; o endereço real atrás de um Ingress não será reconstruído até configurar o peer/CIDR correto.
- **Afetados:** `Program.cs`, `appsettings.json`, rotas YARP, ConfigMap e testes.
- **Impactos:** segurança: sem confiança aberta; operação: ranges devem acompanhar Ingress; desempenho: mínimo; manutenção: rede confiável revisada com topologia.
- **Reversibilidade:** alterar ações por ambiente após prova de origem confiável e teste negativo.

## D017 — Preservar falhas YARP e não repetir requisições

- **Etapas relacionadas:** 6 e 9.
- **Problema:** encaminhar falhas sem revelar endereço interno ou duplicar POST.
- **Alternativas:** retry automático; catch que converte erros; comportamento padrão do YARP sem retries.
- **Decisão adotada:** sem retry/circuit breaker ou transformação de erro. Testes observaram timeout de atividade como `504`, conexão recusada como `502`, `503` e `Retry-After` do destino preservados; path sem rota retorna `404`, path reconhecido com método não permitido retorna `405`.
- **Justificativa:** mantém semântica HTTP/proxy e evita repetir operações de negócio.
- **Benefícios/riscos:** transparência e sem efeitos duplicados; status específico de falha pode variar com fase/protocolo, coberto contra a versão fixada.
- **Afetados:** YARP e testes de falha/timeout.
- **Impactos:** segurança: corpos de erro testados sem endereço; operação: 502/504 visíveis; desempenho: uma tentativa; manutenção: revalidar ao atualizar YARP.
- **Reversibilidade:** qualquer mapeamento futuro exige contrato explícito e nunca pode transformar falha em sucesso.

## D018 — Fixar SDK .NET 10.0.303 e testar contra serviço simulado

- **Etapas relacionadas:** 1–3 e 9.
- **Problema:** SDK 11 era o padrão do ambiente e a API de Identidade não estava rodando; a suíte não deve depender dos serviços reais.
- **Alternativas:** escolher SDK global conforme o diretório atual; fixar SDK 10 já instalado; depender de Identidade/Usuários durante testes.
- **Decisão adotada:** `global.json` fixa SDK 10.0.303 com `rollForward=latestPatch`; integração YARP usa serviço Kestrel efêmero e configuração de destino substituída em teste.
- **Justificativa:** reproduz o alvo .NET 10 e valida proxy sem credenciais ou dependência externa.
- **Benefícios/riscos:** builds previsíveis; equipe precisa instalar SDK 10.0.3xx.
- **Afetados:** `global.json`, solução e testes.
- **Impactos:** segurança: sem tokens reais; operação: versão SDK declarada; desempenho/manutenção: suíte curta e local.
- **Reversibilidade:** atualizar pin após validar o SDK de CI e manter alvo net10.0.

## D019 — Kubernetes privado e validação sem aplicar manifests

- **Etapas relacionadas:** 11 e auditoria final.
- **Problema:** preparar implantação sem publicar serviço nem tocar o cluster `istio-lab` existente.
- **Alternativas:** aplicar no cluster existente; incluir Ingress/certificado sem valores de ambiente; criar Deployment/Service ClusterIP e validar renderização local.
- **Decisão adotada:** Deployment/Service ClusterIP sem Ingress; ConfigMap referencia o Service atual `identidade-api:80` no namespace default de exemplo; Kustomize valida localmente; nenhum recurso foi aplicado.
- **Justificativa:** não há namespace/DNS público/certificados aprovados; identidade Service atual publica HTTP/80.
- **Benefícios/riscos:** sem publicação acidental; endereço deve ser ajustado ao namespace e hop interno continua HTTP.
- **Afetados:** `manifestos/kubernetes/` e `OPERACAO_CONTAINER.md`.
- **Impactos:** segurança: privado sem secrets; operação: Ingress/TLS externo pendente; desempenho: duas réplicas com probes locais; manutenção: ConfigMap ajustável.
- **Reversibilidade:** alterar ConfigMap antes de deployment; eventual remoção de recursos requer ação operacional autorizada.

## D020 — Compose inicia somente Gateway

- **Etapas relacionadas:** 10.
- **Problema:** facilitar execução local sem combinar ciclos de vida ou bancos dos microsserviços.
- **Alternativas:** Compose da plataforma inteira; instrução apenas de `dotnet run`; Compose independente com endereço configurável da Identidade.
- **Decisão adotada:** Compose contém somente Gateway, publica porta host em loopback e aceita `GATEWAY_IDENTIDADE_ENDERECO`/porta/hosts por ambiente.
- **Justificativa:** permite subir o proxy sem Identidade/Usuários/banco e encaminhar quando um serviço de destino local estiver ativo.
- **Benefícios/riscos:** simples e isolado; sem serviço de destino as verificações de saúde locais continuam saudáveis, mas as requisições de negócio falham no proxy.
- **Afetados:** `docker-compose.yml`, Dockerfile e operação local.
- **Impactos:** segurança: sem secret e bind loopback; operação: endpoint configurável; desempenho: um container; manutenção: Compose reduzido.
- **Reversibilidade:** alterar valores ou retirar Compose sem impacto no contrato HTTP.

## D021 — Remover o header `Location` interno da resposta de cadastro

- **Etapas relacionadas:** 4, 9 e 12.
- **Problema:** o código atual da Identidade retorna o cadastro com `CreatedAtAction` e `AcceptedAtAction`; YARP envia ao serviço de destino o Host interno por padrão, e a API de Identidade não processa `X-Forwarded-Host`. O `Location` absoluto pode apontar para `identidade-api`/Host interno, inacessível ao cliente externo.
- **Alternativas:** preservar o header e arriscar expor destino interno/inacessível; encaminhar o Host externo e alterar `AllowedHosts`/forwarding na Identidade (fora do escopo); remover apenas `Location` da resposta pública do endpoint de cadastro.
- **Decisão adotada:** configurar `ResponseHeaderRemove: Location` com condição `Always` somente na rota `POST /api/v1/cadastros`. Método, caminho, query, corpo, status e demais cabeçalhos/corpo permanecem; a resposta da Identidade já fornece `IdentificadorIdentidade`, estado e segredo de consulta no corpo. Nenhuma transformação de resposta é aplicada às outras quatro rotas.
- **Justificativa:** evita divulgar DNS/Host interno e não altera o corpo nem o status definidos pela Identidade. A arquitetura do contrato não exige `Location`; o cliente pode usar o caminho externo versionado com o identificador presente no corpo.
- **Benefícios/riscos:** não vaza endpoint interno e mantém o fluxo de consulta conhecido; clientes que dependam do `Location` emitido diretamente pela Identidade precisam usar o contrato de rota/corpo documentado; essa diferença de header deve ser documentada ao publicar.
- **Afetados:** transform da rota cadastro em `appsettings.json`, teste que injeta `Location` de host interno e documentação de arquitetura.
- **Impactos:** segurança: remove autoridade interna da resposta; operação: cliente não deve seguir Location, usa URI externa versionada; desempenho: desprezível; manutenção: se `AllowedHosts`/forwarding de Host forem coordenados futuramente, revisar e remover transform por nova decisão.
- **Reversibilidade:** simples remover transform, mas somente após confirmar que o Location gerado é externo/canônico e cobrir compatibilidade real.

## D022 — Não adicionar exporter de métricas nesta versão

- **Etapas relacionadas:** 7 e auditoria final.
- **Problema:** o plano inicial mencionava métricas, mas não há backend, protocolo de scrape ou coletor aprovado; uma rota `/metrics` ou dependência OpenTelemetry seria contrato/tecnologia nova.
- **Alternativas:** adicionar endpoint/protocolo de métricas; incluir exporter OpenTelemetry sem backend configurado; manter logs estruturados e contexto W3C padrão, deixando exportação de métricas para uma decisão de plataforma.
- **Decisão adotada:** não adicionar pacote de métricas, exporter ou endpoint. O Gateway registra somente método/status/duração/trace ID sem path, query, corpo ou headers sensíveis; a plataforma pode coletar Activity/métricas nativas quando houver configuração externa compatível.
- **Justificativa:** satisfaz diagnóstico básico sem introduzir dependência, endpoint de operação ou cardinalidade sem consumidor configurado.
- **Benefícios/riscos:** menor superfície e acoplamento; não há dashboard/endpoint de métrica validado nesta entrega, e o ambiente observacional precisará acordar coletor/exporter futuramente.
- **Afetados:** middleware de logs, configuração de níveis e plano de observabilidade.
- **Impactos:** segurança: sem endpoint adicional; operação: logs básicos disponíveis, métricas dependem da plataforma; desempenho: sem exporter; manutenção: simples.
- **Reversibilidade:** adição futura sem alterar os contratos HTTP de negócio, mediante decisão sobre backend, protocolo e labels de baixa cardinalidade.
