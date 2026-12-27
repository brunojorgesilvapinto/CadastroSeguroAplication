# CONTEXTO DO PROJETO — Aplicação de Cadastro

## 1. Objetivo

O projeto implementa cadastro e autenticação de usuários por meio de microsserviços independentes. Também serve como laboratório de aprendizado em arquitetura, nuvem, DevOps, observabilidade e inteligência artificial.

O idioma oficial de todo o projeto é o português brasileiro (pt-BR). Todo código novo deve usar identificadores próprios em português; documentação, comentários, logs, mensagens de validação e exceção, exemplos de código, requisições e respostas devem ser escritos em português. Não criar identificadores próprios em inglês. Permanecem em inglês somente nomes exigidos por APIs, bibliotecas, protocolos, padrões externos e ferramentas.

## 2. Arquitetura definida

A solução contém três aplicações independentes:

### Intermediário

Recebe requisições externas, encaminha-as aos microsserviços e centraliza o roteamento. Poderá evoluir com políticas de autenticação, limitação de requisições e outras responsabilidades de infraestrutura.

Tecnologia prevista: ASP.NET Core e YARP.

### API de Identidade

Responsável por cadastro de identidades, autenticação, validação de credenciais, emissão e validação de tokens e gerenciamento de informações de identidade. Orquestra, por HTTP síncrono, a criação do perfil na API de Usuários.

### API de Usuários

Responsável por consultar usuários, gerenciar perfis e atualizar informações cadastrais.

### Persistência e propriedade dos dados

Cada microsserviço é proprietário exclusivo dos próprios dados e banco. Inicialmente, serviços podem usar a mesma instância MySQL com bancos lógicos separados; não podem compartilhar tabelas nem consultar diretamente os dados uns dos outros.

## 3. Tecnologias definidas

- C# e .NET 10 LTS.
- ASP.NET Core Web API.
- MySQL e Entity Framework Core. A persistência da API de Identidade usa o provedor oficial Oracle Connector/NET, pacote NuGet `MySql.EntityFrameworkCore` 10.0.12, instalado em `Identidade.Infraestrutura`.
- YARP, Docker e Kubernetes.

A versão estável compatível e os requisitos do servidor estão registrados em [ARQUITETURA.md](Identidade/documentacao/ARQUITETURA.md).

Tecnologias adicionais exigem justificativa e aprovação antes de serem introduzidas.

## 4. Organização

Cada aplicação possui solução e ciclo de desenvolvimento independentes. A estrutura de diretórios de alto nível é:

- `Intermediario/`
- `Identidade/`
- `Usuarios/`

Cada aplicação mantém seus projetos, testes, Dockerfile e manifestos Kubernetes próprios, conforme as etapas aprovadas.

## 5. Arquitetura limpa e responsabilidades

As APIs de negócio seguem arquitetura limpa, organizada nas camadas:

- **API:** controladores e configuração HTTP.
- **Aplicacao:** serviços, interfaces, objetos de transferência de dados e casos de uso.
- **Dominio:** entidades, regras e conceitos centrais.
- **Infraestrutura:** persistência, implementações de repositórios e integrações externas.

Direção das dependências na API de Identidade:

- API → Aplicacao.
- API → Infraestrutura somente para composição de dependências.
- Aplicacao → Dominio.
- Infraestrutura → Aplicacao e Dominio.
- Dominio independente das demais camadas.

### 5.1 Controladores

- Responsáveis exclusivamente pela camada HTTP; não implementam regras de negócio nem acessam o banco.
- Delegam operações aos serviços e representam em HTTP o resultado definido pela Aplicacao, sem reinterpretá-lo.
- Documentam pontos de acesso, exemplos, parâmetros, respostas e códigos HTTP com OpenAPI/Swagger.

### 5.2 Serviços e repositórios

- Serviços concentram regras de negócio e casos de uso, não dependem de controladores e retornam o padrão de resultados.
- Serviços implementam tratamento de exceções com `try/catch`, registram detalhes técnicos com segurança e não expõem erros internos ao consumidor.
- Serviços não acessam diretamente o banco; toda persistência é delegada a repositórios.
- Somente repositórios implementados na camada Infraestrutura executam consultas e comandos no banco. Interfaces e implementações permanecem separadas.

### 5.3 Padrão de resultados

Operações usam um contrato consistente com as propriedades `Sucesso`, `Valor` e `Erros`. A Aplicacao determina o resultado; controladores apenas o convertem em resposta HTTP coerente.

### 5.4 Registro de eventos

As mensagens são objetivas, em português brasileiro, e seguem `[NomeArquivo.NomeMetodo] Mensagem relevante.`. Usar níveis de log adequados. Nunca registrar senhas, tokens, credenciais ou dados pessoais sensíveis. Exceções preservam detalhes técnicos nos logs, sem expô-los em respostas.

## 6. Decisões da API de Identidade

- Cadastro cria identidade e mensagem da caixa de saída transacional na mesma transação local; a Aplicacao coordena seu processamento e a Infraestrutura implementa persistência, acesso a dados e concessões temporárias de processamento.
- A recuperação periódica usa `BackgroundService` a cada 30 segundos. Configurações são externalizadas: duas tentativas HTTP síncronas; intervalo inicial de 5 segundos; fator de crescimento 2; máximo de 15 minutos; variação aleatória habilitada.
- Estados de cadastro: `Pendente`, `Ativo` e `RevisaoNecessaria`. Somente `Ativo` autentica.
- A criação de perfil na API de Usuários é HTTP síncrona e idempotente. Cada serviço possui banco próprio.
- Cadastro completo retorna HTTP 201. Cadastro aceito ainda incompleto ou encaminhado para revisão retorna HTTP 202 e informa explicitamente o estado.
- A consulta segura do cadastro exige segredo aleatório separado da chave de idempotência.
- A chave de idempotência do cadastro tem escopo global na API de Identidade e validade de 24 horas desde a criação. O histórico não é removido automaticamente; uma reserva vencida só pode ser liberada por uma nova solicitação quando o cadastro anterior não estiver `Pendente`.
- O identificador de acesso é normalizado para maiúsculas invariantes e comparado sem distinção de maiúsculas/minúsculas, com unicidade também garantida pelo MySQL.
- Token de acesso JWT tem validade inicial de 15 minutos. Token de renovação aleatório tem validade inicial de 7 dias, é armazenado por hash, rotacionado e revogável.

## 7. Segurança e qualidade

- Nunca armazenar senhas em texto puro; usar mecanismo consolidado de derivação de hash com sal aleatório. Não criar algoritmos criptográficos próprios.
- Não expor dados sensíveis em respostas ou logs; manter segredos fora do código-fonte.
- Aplicar princípios SOLID pragmaticamente, injeção de dependência, separação de responsabilidades e código testável.
- Manter configurações externalizadas e evitar duplicação e abstrações desnecessárias.
- Implementar testes unitários, de integração e de resiliência conforme a etapa.

## 8. Evolução planejada

A evolução ocorre gradualmente: microsserviços e comunicação HTTP; autenticação e autorização; Docker e Docker Compose; Kubernetes; OpenTelemetry e rastreamento distribuído com Jaeger; métricas e observabilidade; comunicação assíncrona com RabbitMQ; integrações de inteligência artificial, RAG e agentes.

## 9. Orientações para assistentes de IA

- Respeitar decisões arquiteturais e convenções existentes; não alterar arquitetura por iniciativa própria.
- Antes de mudanças significativas, compreender a estrutura, ler a documentação pertinente, apresentar a abordagem e identificar impactos; aguardar aprovação para mudanças arquiteturais.
- Trabalhar incrementalmente, validar etapas e alterar somente arquivos relacionados.
- Não adicionar bibliotecas sem justificativa e aprovação.
- Quando houver decisão pendente, explicar o motivo e apresentar alternativas antes de prosseguir.
- Aplicar permanentemente a regra de idioma: identificadores próprios em português; documentação, comentários, logs, mensagens de validação/exceção e exemplos em português brasileiro. Nomes oficiais de APIs, bibliotecas, protocolos, padrões externos e interfaces obrigatórias permanecem exatamente como exigidos.

O objetivo é construir software funcional com qualidade de engenharia e preservar as decisões aprovadas.