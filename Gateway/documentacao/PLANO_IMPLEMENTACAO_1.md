# Plano de Implementação 1 — Gateway

> **Estado:** implementação concluída e validada até os limites externos registrados nesta documentação. As decisões tomadas estão em [DECISOES_TOMADAS_IMPLEMENTACAO_1.md](./DECISOES_TOMADAS_IMPLEMENTACAO_1.md).
>
> O nome atual da aplicação e do diretório existente é `Gateway`. Não renomear nem recriar diretórios por causa da referência histórica `Intermediario`.

## 1. Objetivo e escopo

Implementar incrementalmente o proxy reverso independente em ASP.NET Core e YARP, com alvo .NET 10, começando por execução local sem dependências de Identidade/Usuários. Adicionar primeiro um serviço de destino simulado para teste e configurar as cinco rotas externas documentadas da Identidade. A exposição efetiva externa continua condicionada à infraestrutura/Ingress; esta execução não publica o Gateway na Internet.

Gateway não implementa regras de Identidade ou Usuários, não tem banco e não participa da comunicação interna Identidade→Usuários. Testes ponta a ponta da Outbox e da integração entre esses dois serviços pertencem aos projetos desses serviços ou a uma estratégia de integração do sistema.

## 2. Decisões e situação dos serviços

As decisões G1–G10 foram adotadas para esta implementação e registradas com alternativas e impacto em `DECISOES_TOMADAS_IMPLEMENTACAO_1.md`. Nenhum portão de projeto impediu a execução. O pacote YARP foi fixado após confirmar a versão estável 2.3.0 e a compatibilidade documentada com .NET 8+, portanto com .NET 10.

Identidade implementa os cinco contratos externos e a Outbox chama Usuários diretamente pelo endereço externo configurado. Usuários está implementado no workspace e o container local respondeu 200 nas verificações de saúde. A API de Identidade não estava em execução; testes reais de encaminhamento para ela não puderam ser feitos. Não foi enviado POST real de criação a Usuários para evitar alterar dados de um serviço existente. A verificação JWKS continua direta entre serviços, sem rota Gateway.

**Limitação operacional:** o Service Kubernetes atual da Identidade oferece HTTP interno. Gateway não cria Ingress nem TLS e não afirma criptografia no salto Gateway→Identidade; configuração de borda/ingress/TLS permanece requisito de implantação antes de exposição externa.

## 3. Sequência resumida

| Etapa | Resultado verificável | Dependências principais |
|---|---|---|
| 1. Esqueleto ASP.NET Core | Solução .NET 10 executável no diretório atual, sem dependência de serviços. | SDK .NET 10. |
| 2. Inclusão/composição YARP | Host carrega as rotas aprovadas e falha se destino necessário não estiver configurado. | Etapa 1; G10. |
| 3. Serviço de destino simulado | Teste de encaminhamento local com serviço Kestrel efêmero e destino injetado em configuração de teste. | Etapa 2; serviço de teste. |
| 4. Rotas externas da Identidade | Cinco rotas configuradas e testadas localmente; sem Ingress/publicação externa. | Etapa 3; G1; G4. |
| 5. Segurança e isolamento de Usuários | Sem rota para Usuários/JWKS; cabeçalhos e proxies confiáveis testados. | Etapa 4; G2 e G6. |
| 6. Falhas e timeout | `ActivityTimeout=60s`, falhas visíveis, sem repetição automática. | Etapas 3–5; G5. |
| 7. Logs e correlação | Logs sem conteúdo sensível e propagação W3C exercitada. | Etapas 3–6; G7. |
| 8. Verificações de saúde | `/health/live` e `/health/ready` locais, sem chamadas a serviços. | Etapas 2–7; G8. |
| 9. Suíte do Gateway | 16 testes automatizados passam. | Etapas 2–8. |
| 10. Docker/local | Imagem e Compose independentes validados com probes locais. | Etapas 1–9. |
| 11. Kubernetes | YAML renderiza localmente; Service interno e probes definidas; sem apply/Ingress. | Etapa 10; G4, G6, G8, G9. |
| 12. Compatibilidade externa com Identidade | Contratos exercitados por serviço simulado; teste real bloqueado porque a API não estava ativa. | Etapas 9–11; API de Identidade disponível para teste real. |
| 13. Auditoria final | Build/test, vulnerabilidades, Docker/Kustomize, escopo e limitações documentados. | Etapas 1–12. |

## 4. Etapas detalhadas

### Etapa 1 — Estrutura e execução local do ASP.NET Core

- **Objetivo:** criar a estrutura mínima e provar execução local antes de incluir o proxy.
- **Escopo:** solução .NET 10, host ASP.NET Core e projeto de teste; sem YARP, rotas, serviços de negócio, banco ou acesso a outros serviços.
- **Dependências:** execução autorizada e SDK .NET 10 disponível. A pasta `Gateway/` já existe e é o diretório de trabalho; não criar `Intermediario/` nem renomear diretórios.
- **Arquivos/projetos potencialmente envolvidos:** `Gateway.sln`; `codigo-fonte/Gateway.API/`; `testes/Gateway.API.Testes/`; configuração mínima de desenvolvimento somente se necessária à execução local.
- **Implementações previstas:** criar host Web mínimo em .NET 10 e teste de inicialização; manter nomes próprios em português e dependências apenas do framework.
- **Regras arquiteturais:** não criar camadas de negócio, Controller/Service/Repository, banco, migrations, endpoints da Identidade ou credenciais. Não instalar pacote YARP nesta etapa.
- **Testes necessários:** build Release e teste de inicialização local sem serviço de destino.
- **Critérios objetivos de aceite:** host ASP.NET Core inicia e encerra corretamente; solução/testes compilam; não há rotas proxy nem destinos configurados; nenhum outro serviço é requisito.
- **Evidências:** comandos/saídas de build e teste, inicialização local e lista de projetos/dependências.
- **Riscos e pontos de atenção:** manter o esqueleto no diretório Gateway existente; deixar a atualização do contexto compartilhado para ação futura, sem recriação ou renomeação.

### Etapa 2 — Adição e composição do YARP

- **Objetivo:** integrar o proxy suportado em .NET 10 e carregar somente a configuração fechada das rotas aprovadas.
- **Escopo:** referência ao pacote aprovado, composição do YARP, `Routes`/`Clusters` e destino local/externo configurável.
- **Dependências:** Etapa 1; G10 resolvido antes da inclusão do pacote. Microsoft Learn registra que YARP 2.3.0 suporta .NET 8 ou posterior; selecionar versão estável exata e revisar a dependência.
- **Arquivos/projetos potencialmente envolvidos:** projeto do host, `Program.cs`, dependências e testes de inicialização.
- **Implementações previstas:** adicionar `Yarp.ReverseProxy` na versão aprovada; registrar `AddReverseProxy`/carregamento de configuração e mapear o proxy conforme a API oficial; não adicionar provedor dinâmico ou pacote de resiliência.
- **Regras arquiteturais:** nenhuma rota catch-all, endpoint de negócio, política de JWT não aprovada ou destino de produção.
- **Testes necessários:** build, inicialização com destino válido e teste de falha de inicialização sem destino.
- **Critérios objetivos de aceite:** pacote estável/pinado; host inicializa somente com as cinco rotas declaradas e destino obrigatório, sem rota curinga ou fallback.
- **Evidências:** referência/versão do pacote, relatório de restore/build e teste de inicialização.
- **Riscos e pontos de atenção:** compatibilidade geral não substitui a escolha/revisão da versão concreta; não instalar outros pacotes por conveniência.

### Etapa 3 — Rotas e clusters com serviço de destino simulado

- **Objetivo:** provar roteamento YARP local sem aguardar Identidade ou Usuários.
- **Escopo:** teste de integração usando as rotas fechadas da configuração YARP e um serviço de destino Kestrel efêmero. A configuração em memória sobrescreve somente endereço do destino e timeout de teste; não cria rota de simulação.
- **Dependências:** Etapa 2; nenhuma decisão de DNS, Ingress ou serviço real. A fonte `IConfiguration` em memória substitui valores no host de teste.
- **Arquivos/projetos potencialmente envolvidos:** `testes/Gateway.API.Testes/`, preparação de teste do host/YARP e serviço local simulado.
- **Implementações previstas:** iniciar serviço Kestrel efêmero e substituir somente o endereço do destino do cluster por configuração em memória; verificar método, caminho, query string e corpo recebidos. Não adicionar transform de caminho/query.
- **Regras arquiteturais:** `Methods` permanece explícito nas rotas; o serviço simulado não é inserido na configuração de produção; sem banco ou dependência de microsserviços.
- **Testes necessários:** requisição de entrada alcança somente o serviço de destino simulado; URI, query string e corpo são os esperados; teste de método não correspondente e ausência de rota.
- **Critérios objetivos de aceite:** teste reproduzível localmente, sem Internet, Identidade ou Usuários; caminho chega sem rewrite não aprovado; somente o valor de destino é substituído no host de teste.
- **Evidências:** relatório do teste de encaminhamento e captura sanitizada da requisição recebida pelo serviço de destino simulado.
- **Riscos e pontos de atenção:** separar inequivocamente configuração exclusiva de teste e configuração publicada; configurar apenas transform que se pretende testar.

### Etapa 4 — Configuração progressiva das rotas documentadas da Identidade

- **Objetivo:** encaminhar em ambiente local/teste somente os contratos externos aprovados; configurar YARP não publica serviço externamente.
- **Escopo:** `POST /api/v1/cadastros`; `GET /api/v1/cadastros/{identificadorIdentidade}/status`; `POST /api/v1/autenticacao`; `POST /api/v1/autenticacao/renovar`; `POST /api/v1/autenticacao/revogar`. JWKS está excluído por decisão G1.
- **Dependências:** Etapa 3; decisões G1 e G4 registradas. DNS de produção/Ingress não é necessário para testar via serviço de destino simulado.
- **Arquivos/projetos potencialmente envolvidos:** seções `ReverseProxy:Routes`/`Clusters` na fonte de configuração aprovada e testes de contrato/encaminhamento.
- **Implementações previstas:** configurar caminho com `Match.Path` e método com `Match.Methods`; apontar para o cluster de Identidade; definir destino por ambiente e não adicionar transforms de reescrita. As rotas já estão restritas à lista G1 aprovada.
- **Regras arquiteturais:** não inventar aliases, prefixos, cargas, cabeçalhos, claims ou rotas; não incluir `POST /api/v1/usuarios` nem JWKS.
- **Testes necessários:** serviço simulado confirma caminho, método, query string, corpo, status e cabeçalhos contratuais por rota; cadastro retorna sem `Location` do host interno; tentativa de método/caminho não aprovado não deve atingir serviço algum.
- **Critérios objetivos de aceite:** somente rotas e métodos aprovados constam na tabela efetiva; `Idempotency-Key` e `X-Segredo-Consulta` chegam intactos quando aplicáveis; `Location` interno não vaza na resposta de cadastro; nenhuma rota ampla expõe endpoints futuros.
- **Evidências:** configuração de runtime sanitizada e testes por rota/método; testes negativos de Usuários/JWKS e remoção de `Location` interno.
- **Riscos e pontos de atenção:** schemas de requisição/resposta da Identidade não estão integralmente reproduzidos nas arquiteturas; o proxy não os valida nem os inventa. O `Location` removido deve ser revisitado se a Identidade passar a emitir URL externa canônica.

### Etapa 5 — Segurança de borda, cabeçalhos e isolamento de Usuários

- **Objetivo:** verificar que a borda não substitui a segurança dos destinos e não publica a operação serviço-a-serviço de Usuários.
- **Escopo:** políticas de segurança aprovadas; comportamento de `Authorization`, `Idempotency-Key`, `X-Segredo-Consulta` e cabeçalhos encaminhados; evidência negativa de ausência da rota de Usuários.
- **Dependências:** Etapa 4; G2 e G6 adotados. Lista de peers reais só é necessária quando o ingress/proxy existir.
- **Arquivos/projetos potencialmente envolvidos:** configuração de rotas, pipeline ASP.NET Core somente se a decisão exigir, testes de segurança e cabeçalhos.
- **Implementações previstas:** sem validação JWT/autorização no Gateway; serviços validam suas próprias políticas. Confirmar `POST /api/v1/usuarios` e JWKS ausentes da configuração e que nenhum serviço de destino é chamado para esses caminhos. Não criar middleware/cluster/rota para provar ausência.
- **Regras arquiteturais:** passar pelo Gateway não equivale a autorização; preservar os cabeçalhos documentados sem registrá-los; rejeitar confiança indiscriminada em `X-Forwarded-*`; nenhum token de serviço da Identidade é encaminhado pelo Gateway.
- **Testes necessários:** verificar a configuração efetiva sem rota/cluster Usuários; enviar `POST /api/v1/usuarios` e provar que nenhum serviço de destino é chamado (sem fixar status de erro não contratado); testar preservação de cabeçalhos sensíveis com valores sentinela; testar cabeçalho encaminhado forjado e peers confiáveis conforme configuração aprovada.
- **Critérios objetivos de aceite:** nenhuma rota externa do Gateway publica Usuários; nenhuma chamada para Usuários passa pelo proxy; não há confiança ou autorização implícita por atravessar Gateway; segredos ausentes dos logs.
- **Evidências:** asserção automatizada da tabela de rotas/cluster, teste negativo sem chamada ao serviço de destino, teste de cabeçalhos e decisão G2/G6 registrada.
- **Riscos e pontos de atenção:** YARP gera transforms padrão `X-Forwarded-For`, `X-Forwarded-Proto`, `X-Forwarded-Host` e `X-Forwarded-Prefix`; se houver proxy anterior, não aceitar header do cliente como identidade de rede. Não preservar indiscriminadamente headers hop-by-hop.

### Etapa 6 — Timeouts, erros e resiliência

- **Objetivo:** limitar a espera por atividade e apresentar falhas reais do serviço de destino sem duplicar operações.
- **Escopo:** timeout de atividade HTTP por cluster, cancelamento, falha de conexão/serviço de destino e comportamento público de erro.
- **Dependências:** Etapas 3–5; G5 está registrado. YARP documenta `ClusterConfig.HttpRequest.ActivityTimeout` por cluster.
- **Arquivos/projetos potencialmente envolvidos:** configuração de clusters, tratamento de exceção estritamente necessário e testes de integração.
- **Implementações previstas:** configurar `ActivityTimeout=60s` no cluster da Identidade e propagar cancelamento; não configurar repetição automática, circuit breaker ou pacote adicional. Só separar clusters se surgir diferença real aprovada.
- **Regras arquiteturais:** nenhum erro de transporte vira resposta de sucesso; não alterar status de negócio sem contrato; não repetir POST de cadastro, autenticação, renovação ou revogação.
- **Testes necessários:** serviço de destino com atraso, conexão recusada, cliente cancelando, respostas 4xx/5xx, `Retry-After` e observação de uma única chamada; verificar 504 para o timeout de atividade e 502 para conexão recusada na versão YARP fixada, sem expor endereço/stack.
- **Critérios objetivos de aceite:** timeout de atividade configurado em 60s e substituível; no máximo uma tentativa por requisição; status/corpo do destino preservado e falha de proxy sanitizada.
- **Evidências:** relatório de latência/timeout/cancelamento e logs sanitizados.
- **Riscos e pontos de atenção:** `ActivityTimeout` limita atividade por cluster e não necessariamente a duração total da resposta; não criar clusters redundantes sem necessidade.

### Etapa 7 — Logs, correlação e observabilidade

- **Objetivo:** tornar encaminhamentos e falhas diagnosticáveis sem novo contrato de cabeçalho nem vazamento sensível.
- **Escopo:** logs estruturados e contexto padrão de rastreamento. Sem endpoint de métricas/exporter customizado nesta versão.
- **Dependências:** Etapas 3–6; G7 adotado sem header customizado.
- **Arquivos/projetos potencialmente envolvidos:** configuração de logs, filtros de mascaramento, testes e documentação operacional.
- **Implementações previstas:** logs próprios em pt-BR no formato `[NomeArquivo.NomeMetodo] Mensagem relevante.`; campos limitados a rota sem valor sensível, cluster, método, status e duração; usar rastreamento padrão quando presente. Não adicionar exporter ou pacote OpenTelemetry nesta versão.
- **Regras arquiteturais:** não registrar corpo, senha, token, `Authorization`, `X-Segredo-Consulta`, chave idempotente integral nem query sensível; não criar `X-Correlation-ID` sem aprovação; não usar identificadores pessoais como rótulos.
- **Testes necessários:** examinar logs/rastreamentos para sucesso, erro, timeout e requisições com sentinelas; confirmar mascaramento; validar propagação W3C padrão.
- **Critérios objetivos de aceite:** mensagens próprias seguem formato; nenhum sentinela sensível aparece em logs/rastreamentos; nenhum identificador pessoal é incluído em campos operacionais.
- **Evidências:** amostras sanitizadas e teste automatizado de mascaramento.
- **Riscos e pontos de atenção:** verificar também logs HTTP automáticos do host/YARP e ambiente de desenvolvimento.

### Etapa 8 — Health checks do Gateway

- **Objetivo:** distinguir estado do processo e prontidão local sem propagar indisponibilidade de serviço de destino.
- **Escopo:** verificações próprias de vitalidade/prontidão e integração com o host, conforme G8.
- **Dependências:** Etapas 2–7; G8 adotado (`/health/live` e `/health/ready`).
- **Arquivos/projetos potencialmente envolvidos:** configuração de health checks, host e testes.
- **Implementações previstas:** vitalidade do processo; prontidão valida somente host/configuração local de rotas/clusters. Não verificar MySQL nem chamar Identidade/Usuários. Não ativar verificação ativa de saúde do cluster YARP.
- **Regras arquiteturais:** não copiar caminhos de outros serviços como contrato; resposta sem segredos/detalhes; serviço de destino indisponível não deve tornar o processo não pronto nem causar reinício em cascata.
- **Testes necessários:** verificar 200 e JSON genérico; testar configuração com destino inalcançável; confirmar `/health/ready` e `/health/live` 200 sem chamadas remotas ou banco.
- **Critérios objetivos de aceite:** verificações representam Gateway, não a saúde dos microsserviços; caminhos/códigos correspondem à decisão G8; nenhuma migration ou consulta a dependência externa.
- **Evidências:** resultados de testes das probes e resposta sanitizada.
- **Riscos e pontos de atenção:** a documentação de Identidade diverge sobre prontidão, mas isso não determina a saúde do Gateway; manter a verificação do Gateway independente.

### Etapa 9 — Suíte automatizada do Gateway

- **Objetivo:** consolidar regressão unitária e de integração do próprio proxy antes de empacotar.
- **Escopo:** configuração, rotas, serviço de destino simulado, cabeçalhos, segurança negativa, falhas, logs e verificações de saúde.
- **Dependências:** Etapas 2–8; decisões aplicáveis registradas.
- **Arquivos/projetos potencialmente envolvidos:** projetos `testes/Gateway.API.Testes/`, preparação de teste do serviço de destino e configuração de teste.
- **Implementações previstas:** organizar testes reproduzíveis sem dependência de Identidade/Usuários, banco, credenciais reais ou Internet; manter teste de `POST /api/v1/usuarios` sem chamada de serviço de destino.
- **Regras arquiteturais:** dados e endpoints simulados não entram em configuração de produção; sem alterar projetos de outros serviços.
- **Testes necessários:** build/test Release; rota/método/caminho/query string/corpo; cabeçalhos; ausência de Usuários; timeout/cancelamento; mascaramento; saúde independente.
- **Critérios objetivos de aceite:** suíte passa em ambiente limpo e sem serviço externo; cada critério de segurança tem uma asserção observável; falhas não são ignoradas.
- **Evidências:** comando, relatório de testes e lista de cenários cobertos/não cobertos.
- **Riscos e pontos de atenção:** serviço de destino simulado comprova comportamento do Gateway, não compatibilidade ponta a ponta com Identidade.

### Etapa 10 — Docker e ambiente local

- **Objetivo:** executar o Gateway em contêiner isolado apontando para configuração e serviço de destino de teste.
- **Escopo:** Dockerfile, execução local e instruções para fornecer configuração externa; Compose somente se necessário e aprovado.
- **Dependências:** Etapa 9; G4 para origem dos valores de destino; G8 para saúde se houver probe. Testes locais de loopback não dependem de TLS/Ingress de produção (G6/G9).
- **Arquivos/projetos potencialmente envolvidos:** `Gateway/Dockerfile`, arquivo Compose opcional, documentação local e configuração sem segredos.
- **Implementações previstas:** imagem multi-stage .NET 10, usuário sem privilégio, destinos externos à imagem; iniciar sem subir Identidade/Usuários e testar com serviço de destino efêmero.
- **Regras arquiteturais:** não incluir segredos, PEM/PFX, conexão de banco ou migrations; não depender de outros serviços para o boot.
- **Testes necessários:** build e execução da imagem, configuração externa, encaminhamento ao serviço de destino simulado, reinício e inspeção de imagem/logs.
- **Critérios objetivos de aceite:** imagem reproduzível, processo responde, destino configurado externamente e ausência comprovada de segredos.
- **Evidências:** saída de build/run, requisição recebida pelo serviço de destino simulado e auditoria de imagem/configuração.
- **Riscos e pontos de atenção:** nomes de host em contêiner diferem de loopback do host; não fixar endereço de produção.

### Etapa 11 — Kubernetes

- **Objetivo:** preparar implantação do Gateway independente, sem exigir serviço de destino disponível para manter o processo vivo.
- **Escopo:** Deployment, Service `ClusterIP`, configuração externa, verificações de saúde e recursos. Ingress/exposição externa não entra nesta execução.
- **Dependências:** Etapa 10; G4, G6, G8 e G9. DNS/Ingress/TLS público não são necessários para a validação local e não serão inventados/aplicados nesta execução.
- **Arquivos/projetos potencialmente envolvidos:** `Gateway/manifestos/`, ConfigMap sem segredos, referências a Secrets externos e documentação de operação.
- **Implementações previstas:** manifestos próprios, réplica/recursos, rolling update e probes; configurar destinos YARP e exposição conforme ambiente aprovado.
- **Regras arquiteturais:** não compartilhar Deployment com serviços; não expor rota interna de Usuários; nenhuma credencial em manifesto/imagem; sem DB/migrations.
- **Testes necessários:** renderizar os YAMLs com `kubectl kustomize`; revisar Service ClusterIP, probes e ausência de Ingress; não aplicar no cluster existente.
- **Critérios objetivos de aceite:** renderização local válida; Deployment contém usuário sem privilégio, recursos e probes independentes de serviços de destino; nenhuma rota/segredo não aprovado exposto. Não se exige cluster real nesta execução.
- **Evidências:** saída de `kubectl kustomize`, inspeção dos manifests e confirmação de que nenhum recurso foi aplicado.
- **Riscos e pontos de atenção:** Ingress, TLS, CIDRs e namespace são dependências externas; o Service atual da Identidade só oferece HTTP interno.

### Etapa 12 — Compatibilidade externa com Identidade

- **Objetivo:** verificar que o Gateway encaminha os contratos externos publicados pela Identidade sem reinterpretá-los.
- **Escopo:** somente as rotas de cliente externo Identidade→Gateway→Identidade; a chamada interna Identidade→Usuários fica fora desta etapa.
- **Dependências:** Etapas 9–11; contrato documentado e ambiente real da Identidade disponível para teste ponta a ponta. O serviço de destino simulado basta para validar o Gateway isoladamente.
- **Arquivos/projetos potencialmente envolvidos:** testes de contrato Gateway, OpenAPI/documentação da Identidade como entrada de teste, configuração efêmera; sem alterar código/documentos da Identidade.
- **Implementações previstas:** validar via proxy método/caminho/cabeçalhos/status e payload de teste nas cinco rotas; o serviço simulado não é evidência de compatibilidade real. JWKS não tem rota.
- **Regras arquiteturais:** Gateway não implementa Outbox, JWT de serviço nem integração com Usuários; não declarar validação real por teste simulado; não alterar arquivos da Identidade/Usuários.
- **Testes necessários:** contrato externo com a Identidade real somente quando seu host estiver acessível; teste de rota negativa para Usuários e JWKS fica na suíte Gateway. Não executar teste ponta a ponta da Outbox/Usuários.
- **Critérios objetivos de aceite:** todos os métodos/caminhos/cabeçalhos documentados funcionam com serviço de destino simulado; compatibilidade real permanece pendente enquanto a API de Identidade não estiver executando.
- **Evidências:** 16 testes automatizados com serviço simulado, GETs reais de saúde de Usuários e registro de que a API de Identidade não estava ativa; nenhum POST real de criação de perfil.
- **Riscos e pontos de atenção:** esquemas de requisição/resposta da Identidade incompletos na documentação arquitetural; testes de integração Identidade→Usuários pertencem aos serviços ou à estratégia de sistema.

### Etapa 13 — Auditoria final

- **Objetivo:** assegurar que a versão inicial corresponde às decisões aprovadas e não introduz exposição ou responsabilidade indevida.
- **Escopo:** solução Gateway, configuração, dependências, testes, imagem, manifestos e documentação.
- **Dependências:** Etapas 1–12 concluídas e bloqueios externos de compatibilidade registrados; G1–G10 decididos nos pontos aplicáveis.
- **Arquivos/projetos potencialmente envolvidos:** solução e projetos Gateway, `documentacao/ARQUITETURA.md`, `documentacao/PLANO_IMPLEMENTACAO_1.md`, Docker e manifestos próprios.
- **Implementações previstas:** build/test Release; revisar versões/licenças/vulnerabilidades, rotas/métodos/cabeçalhos/transforms, logs, configuração, imagem, probes e contratos; atualizar pendências sem alterar outros microsserviços.
- **Regras arquiteturais:** sem código de negócio, DB, segredo ou rota não aprovada; nenhuma autorização implícita; não incluir teste da Outbox como evidência do Gateway.
- **Testes necessários:** executar suíte completa, teste local simulado, contrato da Identidade se disponível e validações de Docker/Kubernetes aplicáveis.
- **Critérios objetivos de aceite:** evidências de cada etapa; somente rotas aprovadas; sem segredos; documentação coerente; limitações externas explícitas; nenhum teste simulado declarado como ponta a ponta.
- **Evidências:** relatório final com comandos/versões/resultados, inventário de rotas, auditoria de dependências e pendências externas.
- **Riscos e pontos de atenção:** Identidade real e TLS/Ingress não disponíveis limitam somente a validação e publicação externas; não autorizam inventar contratos ou consumidores.

## 5. Resultado da execução e evidências

| Etapa | Estado | Evidência/limitação |
|---|---|---|
| 1. Estrutura e host .NET 10 | Concluída | `Gateway.sln`, host `Gateway.API` e projeto `Gateway.API.Testes`; `global.json` fixa SDK 10.0.303. Execução local e Release build validados. |
| 2. YARP | Concluída | Pacote `Yarp.ReverseProxy` 2.3.0 fixado; host carrega `ReverseProxy` via `IConfiguration`; G10 verificado. |
| 3. Destino simulado | Concluída | Testes usam serviço Kestrel efêmero e substituem destino por configuração de teste. |
| 4. Rotas Identidade | Concluída para configuração/teste | Cinco rotas exatas exercitadas em teste local; `Location` interno da resposta de cadastro removido. Identidade não estava executando, então compatibilidade real ponta a ponta ficou bloqueada. Nenhum Ingress foi criado. |
| 5. Segurança/isolamento Usuários | Concluída | Testes negativos comprovam que `POST /api/v1/usuarios` e JWKS não alcançam destino; cabeçalhos forwarded forjados são sobrescritos quando não há proxy confiável. JWT não é exigido na borda. |
| 6. Erros/timeout | Concluída | Testes observam 504 para timeout, 502 para falha de conexão, preservação de 503/Retry-After e ausência de retries. O teste de cancelamento confirma cancelamento no cliente e uma única chamada ao destino simulado. |
| 7. Logs/correlação | Concluída | Testes não encontram senha/token/chave/corpo sentinela nos logs e verificam propagação do ID de rastreamento W3C. |
| 8. Saúde | Concluída | `/health/live` e `/health/ready` retornam 200 com serviço de destino inalcançável e não fazem chamada remota. |
| 9. Suíte | Concluída | 16 aprovados, 0 reprovados, 0 ignorados. |
| 10. Docker/Compose | Concluída | Imagem Docker e execução local em contêiner validadas: vitalidade e prontidão 200; Compose isolado ficou pronto e foi removido ao final. |
| 11. Kubernetes | Parcial por limite de ambiente | Kustomize renderiza os manifestos; nenhum recurso aplicado. `kubectl apply --dry-run=client` tentou consultar discovery do contexto `istio-lab` e falhou porque a API do cluster não disponibilizou o grupo esperado. Não houve alteração no cluster. |
| 12. Compatibilidade real | Parcial por serviço indisponível | Usuários real respondeu 200 a GET live/ready; nenhum POST mutável foi enviado. Identidade não estava ativa; cinco rotas foram testadas somente contra serviço simulado. |
| 13. Auditoria final | Concluída com limitações registradas | Build Release 0 warnings/0 errors, testes verdes, audit NuGet sem vulnerabilidades, Compose/config e Kustomize verificados; TLS/Ingress não validados. |

**Comandos principais executados:** `dotnet restore Gateway.sln`; `dotnet build Gateway.sln --configuration Release --no-restore`; `dotnet test Gateway.sln --configuration Release`; `dotnet list Gateway.sln package --include-transitive --vulnerable`; `docker compose config --quiet`; `docker build --tag gateway-api:local --file Dockerfile .`; `kubectl kustomize manifestos/kubernetes`.

**Limites de validação:** os 16 testes são automatizados e usam serviço de destino HTTP simulado; não são testes ponta a ponta com Identidade/Usuários. Os GETs de saúde de Usuários são um teste básico real somente leitura. O cancelamento foi validado no cliente e não houve repetição; a fixture `TestServer` não comprovou desconexão TCP no serviço de destino após cancelamento. Não houve implantação Kubernetes real nem validação TLS/Ingress.

## 6. Regra de avanço

As etapas executáveis foram concluídas nesta execução, com as limitações externas acima explicitadas. Uma futura publicação depende de disponibilizar a API de Identidade e provisionar Ingress/TLS, DNS, hosts permitidos e proxy confiável. Nenhum recurso foi aplicado a cluster e nenhum teste simulado é declarado como ponta a ponta.
