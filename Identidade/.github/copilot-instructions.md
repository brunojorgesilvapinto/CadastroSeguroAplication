# Instruções do GitHub Copilot — API de Identidade

## Regra permanente de idioma e nomenclatura

O idioma oficial do projeto é o português brasileiro (pt-BR). Todo identificador próprio novo ou existente deve estar em português, seguindo as convenções de C#: nomes com inicial maiúscula em cada palavra para tipos e membros públicos, e inicial minúscula para variáveis e parâmetros. Não criar identificadores próprios em inglês.

Toda documentação, comentário, documentação XML, mensagem de log, mensagem de validação ou exceção e exemplo de código, requisição ou resposta deve ser escrito em português brasileiro. Os nomes obrigatórios de APIs do .NET, bibliotecas, protocolos, especificações, padrões externos e métodos impostos por interfaces externas permanecem exatamente como exigidos tecnicamente, por exemplo `ControllerBase`, `HttpClient`, `DbContext`, `ILogger`, `Task`, `BackgroundService`, HTTP e JWT. Essa exceção não autoriza identificadores próprios em inglês.

Use `Resultado<T>` com as propriedades `Sucesso`, `Valor` e `Erros` para o padrão de resultados.

## 1. Contexto e tecnologias

Esta aplicação é a API de Identidade, responsável por cadastro de identidade, autenticação, gerenciamento de credenciais e emissão e validação de tokens. Leia `../CONTEXTO_PROJETO.md` e `documentacao/ARQUITETURA.md` antes de mudanças relevantes.

Tecnologias aprovadas: C#, .NET 10 LTS, ASP.NET Core Web API, Entity Framework Core, MySQL, Docker e Kubernetes. O provedor EF Core para MySQL é Oracle Connector/NET, pacote `MySql.EntityFrameworkCore` 10.0.12, referenciado por `Identidade.Infraestrutura`; consulte `documentacao/ARQUITETURA.md` para compatibilidade e requisitos do servidor. Não introduza outros provedores ou bibliotecas sem justificativa e aprovação.

## 2. Arquitetura e dependências

Siga arquitetura limpa com as camadas API, Aplicacao, Dominio e Infraestrutura:

- API → Aplicacao.
- API → Infraestrutura somente para composição de dependências (injeção de dependência).
- Aplicacao → Dominio.
- Infraestrutura → Aplicacao e Dominio.
- Dominio não depende das demais camadas.

Siga o fluxo Controlador → Serviço → Repositorio. Regras de negócio ficam nos serviços; somente os Repositórios da Infraestrutura acessam o banco. Domínio, Aplicação e API não executam consultas nem comandos diretamente. Controladores limitam-se à camada HTTP, delegam à Aplicacao e representam os resultados sem reinterpretá-los. A integração HTTP com a API de Usuários possui interface na Aplicacao e implementação na Infraestrutura.

## 3. Cadastro distribuído e caixa de saída transacional

A API de Identidade persiste identidade, idempotência e operação da caixa de saída na mesma transação local. A Aplicacao coordena o processamento; a Infraestrutura implementa persistência, acesso a dados e concessões temporárias de processamento. Um `BackgroundService` hospedado na API chama periodicamente o caso de uso da Aplicacao; não colocar regras de negócio no processo hospedado.

A criação do perfil na API de Usuários é síncrona por HTTP e idempotente nos dois serviços. Cada serviço é dono exclusivo do próprio banco. Garantir recuperação após falha, reinicialização e execução em múltiplas instâncias, usando concessões temporárias persistidas e idempotência remota.

Parâmetros externalizados iniciais: duas tentativas HTTP síncronas no total; espera inicial de 5 segundos; fator de crescimento 2; máximo de 15 minutos; variação aleatória habilitada; consulta da caixa de saída a cada 30 segundos. Falhas transitórias mantêm `Pendente`; falhas permanentes levam a `RevisaoNecessaria`; sucesso leva a `Ativo`. Somente `Ativo` pode autenticar.

Cadastro completo retorna HTTP 201. Cadastro incompleto ou encaminhado para revisão retorna HTTP 202 e inclui o estado. A consulta segura utiliza segredo aleatório separado da chave de idempotência.

## 4. Padrão de resultados e erros

Todas as operações dos serviços retornam `Resultado<T>` com `Sucesso`, `Valor` e `Erros`. Os controladores convertem o resultado em HTTP sem alterar a decisão da Aplicacao.

Todos os serviços tratam exceções com `try/catch`, sem descartá-las silenciosamente. Preservar contexto e registrar detalhes técnicos com segurança; nunca expor pilhas de chamada, mensagens internas ou dados sensíveis em respostas. Evitar tratamento redundante.

## 5. Registro de eventos e segurança

Todas as mensagens de log são escritas em português brasileiro e seguem exatamente `[NomeArquivo.NomeMetodo] Mensagem relevante.`. Usar registro estruturado de eventos, objetivo e níveis adequados (`Information`, `Warning`, `Error`, `Debug`, nomes oficiais da biblioteca). Nunca registrar senhas, tokens, credenciais, segredos de consulta ou informações pessoais sensíveis, inclusive em nível de depuração.

Nunca armazenar senhas em texto puro. Usar mecanismo consolidado e seguro de derivação de hash com sal aleatório; não criar criptografia própria. Manter segredos fora do código. Validar entradas e não expor informações sensíveis em respostas ou logs.

## 6. Documentação e testes

Documentar APIs com OpenAPI/Swagger: pontos de acesso, parâmetros, objetos de requisição e resposta, exemplos e códigos HTTP. Todos os textos e exemplos devem estar em português, salvo nomes técnicos oficiais obrigatórios.

Criar testes unitários para regras de domínio e aplicação e testes de integração quando apropriado. Testar transições de estado, concorrência, idempotência, falhas distribuídas e recuperação. Manter configurações externas e evitar abstrações desnecessárias.

## 7. Fluxo de trabalho

Antes de uma alteração significativa, entender a estrutura, ler a documentação, explicar a abordagem e os impactos e aguardar aprovação para decisões arquiteturais. Implementar incrementalmente, validar cada etapa e alterar apenas arquivos relacionados. Não avançar etapas sem solicitação. Se houver conflito ou decisão pendente, interromper a parte afetada e apresentar alternativas.