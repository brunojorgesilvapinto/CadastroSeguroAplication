# CadastroSeguroAplication

Plataforma de cadastro e autenticação construída com três aplicações independentes: **Gateway**, **Identidade** e **Usuários**. O repositório contém código-fonte, testes automatizados, imagens Docker, manifestos Kubernetes, scripts de provisionamento e documentação para reproduzir o ambiente.

> **Objetivo deste README:** ser o ponto de entrada de uma pessoa ou de um agente de IA que acabou de clonar o repositório. Leia este arquivo primeiro e siga as referências na ordem indicada. Não presuma que um comando foi executado só porque está documentado.

## 1. O que o projeto faz

O fluxo principal implementado é:

1. Um cliente envia um cadastro ao Gateway.
2. O Gateway encaminha a requisição à API de Identidade por meio do YARP.
3. Identidade valida os dados, cria a identidade e registra o evento da caixa de saída transacional (Outbox) no próprio banco.
4. Identidade chama a API de Usuários por HTTP síncrono para criar o perfil. Essa chamada é autenticada por um JWT de serviço assinado com RS256.
5. Usuários valida o JWT consultando as chaves públicas JWKS publicadas por Identidade e grava o perfil no banco que lhe pertence.
6. Quando a integração é concluída, o cadastro fica `Ativo`. Se a dependência estiver temporariamente indisponível, o cadastro pode ficar `Pendente` e a Outbox tenta novamente. Falhas permanentes podem levar a `RevisaoNecessaria`.
7. O cliente pode autenticar-se na API de Identidade e receber tokens de acesso e renovação.

```mermaid
flowchart TD
    Cliente[Cliente / Postman] --> Gateway[Gateway - YARP]
    Gateway --> Identidade[API de Identidade]
    Identidade -->|HTTPS + JWT de serviço RS256| Usuarios[API de Usuários]
    Usuarios -->|HTTPS + consulta JWKS| Identidade
    Identidade --> DBI[(MySQL: identidade)]
    Identidade --> Outbox[(Outbox no banco Identidade)]
    Usuarios --> DBU[(MySQL: usuarios)]
```

### Responsabilidade de cada aplicação

| Aplicação | Responsabilidade | Persistência |
|---|---|---|
| Gateway | Entrada HTTP, roteamento e encaminhamento com YARP | Não possui banco |
| Identidade | Cadastro, credenciais, autenticação, tokens, JWKS, Outbox e coordenação da criação de perfil | MySQL próprio: `identidade` |
| Usuários | Criação e gerenciamento de perfis e validação do token de serviço | MySQL próprio: `usuarios` |

Os bancos são separados por propriedade: nenhum serviço deve consultar diretamente as tabelas do outro. Podem compartilhar uma instância física MySQL, mas usam bancos lógicos e credenciais independentes.

## 2. Estado funcional e limites conhecidos

O repositório implementa as três APIs, integração Identidade → Usuários, persistência, migrations, autenticação, Docker e implantação Kubernetes para laboratório local.

**Rotas publicadas pelo Gateway atualmente:**

| Método | Caminho | Finalidade |
|---|---|---|
| POST | `/api/v1/cadastros` | Criar cadastro |
| GET | `/api/v1/cadastros/{identificadorIdentidade}/status` | Consultar situação com segredo de consulta |
| POST | `/api/v1/autenticacao` | Autenticar e emitir tokens |
| POST | `/api/v1/autenticacao/renovar` | Rotacionar token de renovação |
| POST | `/api/v1/autenticacao/revogar` | Revogar a família de renovação |

O Gateway **não** publica rotas para a API de Usuários nem para o JWKS. Identidade chama Usuários diretamente, e Usuários consulta o JWKS diretamente em Identidade. Não invente endpoints adicionais: confira os controladores e a configuração YARP antes de propor chamadas.

Não existe endpoint HTTP de leitura de perfil em Usuários no estado atual. A confirmação do perfil deve ser feita por consulta read-only no banco proprietário, conforme o guia.

Este repositório é um laboratório de engenharia e aprendizado, não uma distribuição pronta para produção. Antes de qualquer uso real, é necessário revisar arquitetura, threat model, políticas de rede/RBAC, gestão e rotação de segredos, backups e recuperação, certificados públicos, exposição externa, alta disponibilidade, monitoramento, capacidade e requisitos legais/operacionais. O MySQL em cada namespace usa um StatefulSet de uma réplica; isso não equivale a alta disponibilidade.

## 3. Segurança implementada

A segurança abaixo descreve o código e os manifestos existentes; não significa que o sistema tenha sido submetido a auditoria independente.

### Identidade e credenciais

- Senhas não devem ser armazenadas em texto puro; a API usa mecanismo consolidado de hash de senha.
- Identificador de acesso é normalizado e possui unicidade no banco.
- Cadastro exige `Idempotency-Key`; a chave evita duplicidade de operações e tem validade inicial documentada de 24 horas.
- Consulta de situação exige `X-Segredo-Consulta`, segredo aleatório distinto da chave de idempotência.
- Token de acesso JWT é assinado com **RS256** e tem validade padrão de **15 minutos**.
- Token de renovação é opaco, tem validade padrão de **7 dias**, é armazenado como hash, rotacionado e permite revogação da família.
- As chaves públicas de assinatura são publicadas no endpoint interno `/.well-known/jwks.json`.

### Comunicação entre serviços

- Identidade chama Usuários com HTTPS no Kubernetes e JWT de serviço RS256.
- O JWT de serviço tem emissor, audiência, cliente, identificador de chave (`kid`) e escopo validados por Usuários.
- Usuários consulta JWKS diretamente em Identidade; não recebe chave privada.
- Certificados TLS do laboratório têm SANs correspondentes aos DNS dos Services e usam uma CA de laboratório confiável. A validação TLS permanece habilitada nos serviços.
- HTTP entre processos só é permitido no cenário local de desenvolvimento, com configuração explícita; não use essa exceção no Kubernetes.

### Persistência, segredos e execução dos containers

- Identidade e Usuários possuem bancos e credenciais independentes.
- O bootstrap Kubernetes gera credenciais, HMAC, certificados e chaves RSA novos para aquele ambiente.
- A chave privada da CA do laboratório permanece na máquina que executa o bootstrap; não é enviada ao cluster.
- Segredos são guardados fora do repositório, em `%LOCALAPPDATA%\AplicacaoCadastro\kubernetes-segredos`, com ACL restrita ao usuário que executou o script.
- Os Pods das APIs executam como usuário não root, sem elevação de privilégios, com sistema de arquivos raiz somente leitura, capabilities removidas, probes e limites/solicitações de recursos.
- O bootstrap se recusa a sobrescrever segredos existentes. Não o execute novamente sobre um ambiente já provisionado.
- **Secrets do Kubernetes não são, por si só, um cofre criptográfico:** seus valores são codificados em Base64. Em produção, use secret manager apropriado e criptografia em repouso do armazenamento do cluster.

### Limitação importante do Gateway

As cinco rotas YARP atualmente configuradas usam política anônima no Gateway. Isso não significa que todas as operações internas sejam anônimas: a API de Usuários exige JWT de serviço no endpoint de criação de perfil, e a consulta de status exige o segredo próprio. Porém, não afirme que o Gateway aplica autorização JWT de usuário em todas as rotas. Consulte `Gateway/codigo-fonte/Gateway.API/appsettings.json` e os controladores antes de alterar essa conclusão.

## 4. Tecnologias e ferramentas

### Tecnologias usadas no repositório

- C# / ASP.NET Core / **.NET 10**.
- MySQL **8.4** e Entity Framework Core 10.
- Provedor Oracle Connector/NET `MySql.EntityFrameworkCore` na persistência.
- YARP como reverse proxy.
- Docker / Docker Compose.
- Kubernetes com kind e Kustomize.
- OpenSSL para geração local de certificados e material criptográfico.
- PowerShell no Windows para os procedimentos documentados.

O Gateway fixa o SDK em `Gateway/global.json`: versão base `10.0.400`, com `rollForward: latestFeature`. Instale um SDK .NET 10 compatível; a versão mais recente de manutenção da linha 10.0 é adequada.

### Máquina recomendada

Para o caminho Kubernetes local:

- Windows 10/11 x64 atualizado.
- Virtualização habilitada na BIOS/UEFI.
- WSL 2 instalado e atualizado.
- Pelo menos 8 GB de RAM disponíveis para Docker; 16 GB é mais confortável para IDE, IA e os containers simultâneos.
- Espaço livre em disco para imagens Docker, volumes MySQL e dependências NuGet.
- Conexão com a internet para baixar instaladores, imagens Docker e pacotes NuGet.

### Instalação dos pré-requisitos

Abra PowerShell. Se o comando `winget` não existir, instale/atualize o **App Installer** pela Microsoft Store ou consulte a [documentação do WinGet](https://learn.microsoft.com/pt-br/windows/package-manager/winget/).

| Ferramenta | Obrigatória? | Instalação / download |
|---|---|---|
| Git | Sim, para clonar o repositório | [Git para Windows](https://git-scm.com/download/win) |
| Docker Desktop | Sim, para build e cluster kind | [Instalação oficial no Windows](https://docs.docker.com/desktop/setup/install/windows-install/) |
| .NET SDK 10 | Recomendado para editar, compilar e testar no host; os Dockerfiles já usam SDK dentro das imagens | [Download .NET 10](https://dotnet.microsoft.com/pt-br/download/dotnet/10.0) |
| OpenSSL | Sim, para o script de segredos/certificados | [Shining Light OpenSSL](https://slproweb.com/products/Win32OpenSSL.html) |
| kind | Sim, para o cluster local descrito | [Quick Start oficial](https://kind.sigs.k8s.io/docs/user/quick-start/) |
| kubectl | Sim, para administrar o cluster | [Instalação oficial no Windows](https://kubernetes.io/docs/tasks/tools/install-kubectl-windows/) |
| Visual Studio Code ou IDE equivalente | Sim, para editar o projeto | [Visual Studio Code](https://code.visualstudio.com/Download) |
| Postman | Opcional; cliente para executar os contratos HTTP | [Download do Postman](https://www.postman.com/downloads/) |

Se preferir instalar ferramentas disponíveis pelo WinGet, execute os comandos abaixo individualmente. O Docker Desktop deve ser instalado pelo procedimento oficial e iniciado manualmente:

```powershell
winget install --id Git.Git -e
winget install --id Microsoft.DotNet.SDK.10 -e
winget install --id ShiningLight.OpenSSL.Light -e
winget install --id Kubernetes.kind -e
winget install --id Kubernetes.kubectl -e
winget install --id Microsoft.VisualStudioCode -e
```

Depois de instalar, feche e abra novamente o PowerShell para atualizar o PATH. Se `openssl` não for reconhecido, localize `openssl.exe` na instalação do OpenSSL e adicione a pasta `bin` ao PATH do Windows. O script requer que o comando `openssl` seja encontrado pelo PowerShell.

No Docker Desktop:
1. Inicie o Docker Desktop.
2. Aceite os termos aplicáveis.
3. Use **Linux containers** e o backend WSL 2.
4. Aguarde o Engine ficar pronto.

Verifique as instalações:

```powershell
git --version
docker version
docker compose version
dotnet --list-sdks
openssl version
kind version
kubectl version --client
```

Se `docker version` não mostrar também a seção Server, o Docker Desktop ainda não está pronto. Não continue para o build ou criação do cluster até corrigir isso.

## 5. Como orientar uma IA a executar o repositório

Se você é um agente de IA trabalhando neste repositório, siga estas regras antes de executar comandos:

1. Leia este README por inteiro.
2. Leia `CONTEXTO_PROJETO.md`.
3. Leia `GUIA_EXECUCAO_COMPLETA.md` por inteiro, principalmente as seções 3, 5, 11, 12, 13 e 14.
4. Leia os documentos `ARQUITETURA.md` e `OPERACAO_CONTAINER*.md` de Gateway, Identidade e Usuários antes de alterar ou operar esses serviços.
5. Consulte os manifestos e scripts citados no passo que estiver executando. O código e os manifestos atuais prevalecem sobre planos históricos de implementação.
6. Não invente arquivos, variáveis, rotas, nomes de Secrets, comandos ou respostas HTTP. Confirme cada item no repositório.
7. Execute um passo por vez, confira a saída e só então avance. Se houver erro, pare, explique a causa com base nos arquivos e corrija antes de continuar.
8. Não imprima, copie para o chat, registre em logs ou versione senhas, tokens, chaves privadas, PFX, connection strings com credenciais ou valores de Secrets.
9. Não execute comandos destrutivos como excluir cluster, PVC, volume Docker, banco ou diretório de segredos sem autorização explícita.
10. Não execute o script de bootstrap novamente se a pasta de segredos ou Secrets já existirem.
11. Não aplique os Deployments antes de os dois Jobs de migration terminarem com sucesso.
12. Não declare o ambiente pronto sem validar Pods, PVCs, migrations, probes, JWKS, comunicação entre serviços e fluxo funcional.

O objetivo é reproduzir o estado implementado, não reescrever a arquitetura. A IA deve explicar em linguagem simples o que está fazendo, porque uma pessoa sem experiência precisa conseguir acompanhar e interromper o processo.

## 6. Caminho recomendado: implantação Kubernetes local

Este é o caminho principal para reproduzir o ambiente completo em uma máquina Windows nova. O procedimento detalhado, com comandos completos e verificações, está em **[GUIA_EXECUCAO_COMPLETA.md](GUIA_EXECUCAO_COMPLETA.md), seção 11**. Siga a ordem abaixo; não pule etapas.

### Etapa 1 — Clonar o repositório

Escolha uma pasta de desenvolvimento e clone a branch principal:

```powershell
New-Item -ItemType Directory -Force 'C:\Dev' | Out-Null
Set-Location 'C:\Dev'
git clone https://github.com/brunojorgesilvapinto/CadastroSeguroAplication.git AplicacaoCadastro
Set-Location 'C:\Dev\AplicacaoCadastro'
```

Se o repositório já existir, use `git pull origin main` e confirme que não há alterações locais que serão sobrescritas.

### Etapa 2 — Criar ou selecionar o cluster kind

O nome usado pelo runbook é `cadastro-lab`:

```powershell
kind get clusters
```

Se ainda não existir:

```powershell
kind create cluster --name cadastro-lab
```

Selecione e valide o contexto:

```powershell
kubectl config use-context kind-cadastro-lab
kubectl config current-context
kubectl get nodes
kubectl get storageclass
```

O contexto esperado é `kind-cadastro-lab`. Os StatefulSets MySQL deste repositório exigem uma StorageClass chamada **`standard`**, provisionada pelo driver `rancher.io/local-path`, com `WaitForFirstConsumer`. No ambiente de laboratório validado, essa classe já existe e é a padrão. Se ela não existir na máquina nova, pare aqui e siga a [documentação do provisionador Rancher local-path](https://github.com/rancher/local-path-provisioner#deployment). A instalação padrão desse projeto pode criar uma classe chamada `local-path`; neste repositório, a classe consumida pelos manifestos deve se chamar `standard`, mantendo o provisionador `rancher.io/local-path` e o modo `WaitForFirstConsumer`. Só prossiga depois de confirmar a classe e a capacidade de provisionar PVCs; não tente iniciar MySQL com PVC pendente. Os manifestos que definem esse requisito são `Identidade/manifestos/kubernetes/mysql.yaml` e `Usuarios/manifestos/kubernetes/mysql.yaml`.

### Etapa 3 — Gerar segredos exclusivos do cluster

O script `scripts/kubernetes/Initialize-KindSecrets.ps1` prepara os namespaces e cria todos os Secrets necessários. Ele gera credenciais independentes para os dois bancos, HMAC, pares RSA, certificados TLS, CA de laboratório e certificado de Data Protection.

Execute uma única vez:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro'
./scripts/kubernetes/Initialize-KindSecrets.ps1
```

O script valida cluster, contexto, ferramentas e ausência de Secrets prévios. Ele não sobrescreve uma instalação existente. Os arquivos privados ficam em `%LOCALAPPDATA%\AplicacaoCadastro\kubernetes-segredos`; preserve essa pasta enquanto o cluster e seus dados estiverem em uso. Não abra, imprima ou envie os arquivos ao agente de IA. A chave privada da CA permanece fora do cluster.

Leia o próprio script antes de executá-lo se quiser entender o que será criado. O guia detalhado explica todos os Secrets e suas finalidades.

### Etapa 4 — Construir as cinco imagens

Execute os builds a partir dos diretórios de cada aplicação:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Gateway'
docker build -t cadastro-seguro/gateway:local -f Dockerfile .

Set-Location 'C:\Dev\AplicacaoCadastro\Identidade'
docker build -t cadastro-seguro/identidade:local -f Dockerfile .
docker build -t cadastro-seguro/identidade-migracoes:local -f Dockerfile.migracoes .

Set-Location 'C:\Dev\AplicacaoCadastro\Usuarios'
docker build -t cadastro-seguro/usuarios:local -f Dockerfile .
docker build -t cadastro-seguro/usuarios-migracoes:local -f Dockerfile.migracoes .
```

Os Dockerfiles de migração criam imagens com SDK .NET 10 e EF CLI 10.0.12. As connection strings são lidas dos Secrets em tempo de execução; não são embutidas nas imagens.

### Etapa 5 — Carregar as imagens no kind

```powershell
$cluster = 'cadastro-lab'
kind load docker-image cadastro-seguro/gateway:local --name $cluster
kind load docker-image cadastro-seguro/identidade:local --name $cluster
kind load docker-image cadastro-seguro/identidade-migracoes:local --name $cluster
kind load docker-image cadastro-seguro/usuarios:local --name $cluster
kind load docker-image cadastro-seguro/usuarios-migracoes:local --name $cluster
```

As imagens usam tags locais e `imagePullPolicy: Never`; não são enviadas a um registry.

### Etapa 6 — Criar bancos e PVCs

Volte à raiz do repositório (os builds anteriores mudaram o diretório atual):

```powershell
Set-Location 'C:\\Dev\\AplicacaoCadastro'
```

Com o contexto correto e os Secrets existentes, aplique somente os manifestos MySQL:

```powershell
kubectl apply -n identidade -f .\Identidade\manifestos\kubernetes\mysql.yaml
kubectl apply -n usuarios -f .\Usuarios\manifestos\kubernetes\mysql.yaml
kubectl rollout status -n identidade statefulset/mysql
kubectl rollout status -n usuarios statefulset/mysql
kubectl get pvc -n identidade
kubectl get pvc -n usuarios
```

Os dois PVCs devem ficar `Bound`. Se estiverem `Pending`, não avance para migrations: investigue a StorageClass e o provisionador.

### Etapa 7 — Preparar ConfigMaps e Services

Aplique ConfigMaps e Services, sem aplicar ainda os Deployments:

```powershell
kubectl apply -n gateway -f .\Gateway\manifestos\kubernetes\configmap.yaml
kubectl apply -n gateway -f .\Gateway\manifestos\kubernetes\service.yaml
kubectl apply -n identidade -f .\Identidade\manifestos\kubernetes\configmap.yaml
kubectl apply -n identidade -f .\Identidade\manifestos\kubernetes\service.yaml
kubectl apply -n usuarios -f .\Usuarios\manifestos\kubernetes\configmap.yaml
kubectl apply -n usuarios -f .\Usuarios\manifestos\kubernetes\service.yaml
```

### Etapa 8 — Executar migrations dentro do cluster

Os Jobs usam as imagens de migration e os Secrets criados anteriormente. Eles aplicam o schema nos bancos vazios dentro do cluster. Não reutilizam banco, volume ou dump da máquina.

```powershell
kubectl delete job migrar-schema -n identidade --ignore-not-found
kubectl apply -n identidade -f .\Identidade\manifestos\kubernetes\migration-job.yaml
kubectl wait -n identidade --for=condition=complete job/migrar-schema --timeout=10m
if ($LASTEXITCODE -ne 0) { kubectl logs -n identidade job/migrar-schema; throw 'Migration de Identidade falhou.' }

kubectl delete job migrar-schema -n usuarios --ignore-not-found
kubectl apply -n usuarios -f .\Usuarios\manifestos\kubernetes\migration-job.yaml
kubectl wait -n usuarios --for=condition=complete job/migrar-schema --timeout=10m
if ($LASTEXITCODE -ne 0) { kubectl logs -n usuarios job/migrar-schema; throw 'Migration de Usuarios falhou.' }
```

**As duas migrations precisam terminar com sucesso antes de iniciar as APIs.** Em caso de falha, leia os logs do Job, corrija a causa e recrie apenas o Job. Não apague PVCs para tentar resolver uma falha de migration.

### Etapa 9 — Aplicar os três serviços

Somente depois de ambos os Jobs concluídos:

```powershell
kubectl apply -k .\overlays\kind
kubectl rollout status -n usuarios deployment/usuarios-api
kubectl rollout status -n identidade deployment/identidade-api
kubectl rollout status -n gateway deployment/gateway-api
```

A composição Kustomize está em `overlays/kind/kustomization.yaml` e referencia os manifestos de cada serviço. O Gateway não possui banco.

### Etapa 10 — Validar a implantação

```powershell
kubectl get pods -n gateway
kubectl get pods -n identidade
kubectl get pods -n usuarios
kubectl get pvc -n identidade
kubectl get pvc -n usuarios
kubectl get jobs -n identidade
kubectl get jobs -n usuarios
```

Pods das APIs devem ficar prontos; os Jobs de migration devem aparecer como `Complete`; PVCs devem estar `Bound`. Probes de readiness verificam prontidão da aplicação e dependências configuradas.

Para testes HTTPS, port-forward, validação de certificados, JWKS, cadastro, consulta de status, autenticação, renovação e revogação, siga **[GUIA_EXECUCAO_COMPLETA.md](GUIA_EXECUCAO_COMPLETA.md), seção 11.2, etapas 12 e 13**. Os comandos incluem a CA local e o hostname correto; não desative a validação TLS como solução permanente.

## 7. Desenvolvimento e testes fora do Kubernetes

O guia completo também descreve o cenário alternativo de desenvolvimento local:

- MySQL 8.4 em containers Docker.
- Migrations aplicadas separadamente em cada banco.
- Identidade, Usuários e Gateway executados como processos .NET no host.
- Comunicação HTTP local explicitamente permitida apenas em Development.
- Testes manuais dos contratos HTTP e consultas read-only para comprovar perfil e Outbox.

Consulte `GUIA_EXECUCAO_COMPLETA.md`, seções 4 a 9. Não confunda esse cenário com o Kubernetes: os Compose individuais têm redes isoladas e não compõem, sozinhos, uma plataforma integrada.

Para executar testes automatizados, use as soluções independentes:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Gateway'
dotnet test Gateway.sln --configuration Release

Set-Location 'C:\Dev\AplicacaoCadastro\Identidade'
dotnet test Identidade.sln --configuration Release

Set-Location 'C:\Dev\AplicacaoCadastro\Usuarios'
dotnet test Usuarios.sln --configuration Release
```

Os testes de integração usam Testcontainers e exigem Docker Engine ativo. Para testar apenas código, leia os projetos de teste e selecione os testes unitários correspondentes.

## 8. Estrutura do repositório

```text
/
├── README.md                         # Este ponto de entrada
├── CONTEXTO_PROJETO.md               # Regras, objetivos e decisões globais
├── GUIA_EXECUCAO_COMPLETA.md         # Runbook local, Docker, Kubernetes e testes
├── kustomization.yaml                # Composição Kubernetes base
├── overlays/
│   └── kind/                         # Overlay para o cluster kind
├── scripts/
│   └── kubernetes/
│       └── Initialize-KindSecrets.ps1 # Bootstrap seguro dos Secrets do laboratório
├── Gateway/
│   ├── codigo-fonte/
│   ├── documentacao/
│   ├── manifestos/kubernetes/
│   └── Dockerfile
├── Identidade/
│   ├── codigo-fonte/
│   ├── documentacao/
│   ├── manifestos/kubernetes/
│   ├── Dockerfile
│   └── Dockerfile.migracoes
└── Usuarios/
    ├── codigo-fonte/
    ├── documentacao/
    ├── manifestos/kubernetes/
    ├── Dockerfile
    └── Dockerfile.migracoes
```

### Documentos que devem ser consultados

| Arquivo | Quando ler |
|---|---|
| `CONTEXTO_PROJETO.md` | Regras globais, idioma, arquitetura limpa e decisões de negócio |
| `GUIA_EXECUCAO_COMPLETA.md` | Instalação, configuração, comandos, validação e troubleshooting |
| `Gateway/documentacao/ARQUITETURA.md` | Responsabilidades, rotas e configuração do Gateway |
| `Identidade/documentacao/ARQUITETURA.md` | Cadastro, autenticação, Outbox, segurança e persistência de Identidade |
| `Usuarios/documentacao/ARQUITETURA.md` | Perfil, autorização de serviço, JWKS e persistência de Usuários |
| `*/documentacao/OPERACAO_CONTAINER*.md` | Operação de cada container e Kubernetes |
| `*/manifestos/kubernetes/` | Configuração efetivamente aplicada ao cluster |
| `scripts/kubernetes/Initialize-KindSecrets.ps1` | Geração e criação dos Secrets do laboratório |

Os documentos `PLANO_IMPLEMENTACAO_*` e `DECISOES_TOMADAS_*` registram histórico. Eles ajudam a entender o motivo de decisões, mas não devem ser tratados como descrição automática do estado atual. Em divergência, confira código, testes, configurações e manifestos atuais.

## 9. Troubleshooting e recuperação

Antes de corrigir qualquer falha:
1. Identifique o comando e o passo exato que falhou.
2. Leia a mensagem completa e consulte a linha correspondente no guia.
3. Verifique contexto Kubernetes, namespace, nome do recurso e estado de dependências.
4. Leia logs sem imprimir Secrets ou variáveis sensíveis.
5. Faça a menor correção possível e repita somente a etapa afetada.

A seção 12 do guia contém uma tabela de sintomas e causas. Regras importantes:

- `/health/live` confirma que o processo está vivo; não prova que todos os serviços dependentes estejam acessíveis.
- `/health/ready` é a verificação de prontidão.
- JWKS é consultado diretamente por Usuários; um 404 no Gateway para `/.well-known/jwks.json` é esperado.
- Um 400 por campos obrigatórios ausentes em um POST de cadastro indica que a requisição chegou à validação HTTP, não que o cadastro tenha sido concluído.
- Não remova PVCs, StatefulSets, volumes ou Secrets como primeira tentativa de correção.
- O script de bootstrap é de execução única por ambiente e não realiza rotação de segredos.

## 10. Idioma e convenções de contribuição

O idioma oficial do projeto é português brasileiro (pt-BR). Identificadores próprios, documentação, comentários, logs, mensagens, exemplos e testes devem usar português. Nomes exigidos por APIs, bibliotecas, protocolos, padrões externos e ferramentas permanecem conforme a nomenclatura oficial.

Respeite a separação de camadas, propriedade dos bancos e contratos HTTP existentes. Não introduza bibliotecas, serviços, endpoints ou padrões arquiteturais sem justificar a necessidade e avaliar o impacto. Toda mudança deve incluir testes e atualização da documentação pertinente.

---

**Comece pela seção 5 se estiver usando uma IA.** Ela define a ordem de leitura e as regras que evitam os erros mais comuns de uma implantação assistida.
