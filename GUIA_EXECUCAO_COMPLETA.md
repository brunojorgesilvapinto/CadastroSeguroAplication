# Guia completo de configuração e execução — AplicacaoCadastro

Este guia descreve como preparar e executar localmente o estado atual de `Gateway`, `Identidade` e `Usuarios` no Windows. Ele documenta a implementação existente; não cria funcionalidades, bancos, segredos ou manifestos. **Os comandos apresentados são para execução futura pelo desenvolvedor; não foram executados nesta elaboração.**

## 1. Como ler este guia

- **Confirmado por código:** comportamento visto em projetos, configurações, migrations, endpoints e testes.
- **Confirmado por documentação:** procedimento ou limite operacional registrado nos documentos de cada serviço.
- **Não validado em execução nesta tarefa:** nenhum serviço, banco, container, teste de negócio ou cluster foi iniciado por este guia.
- As senhas e chaves nos comandos são geradas localmente; não copie valores reais para arquivos versionados, terminal compartilhado ou logs.
- Execute os comandos no PowerShell. Os diretórios e caminhos abaixo correspondem ao workspace `C:\Dev\AplicacaoCadastro`.

## 2. Arquitetura e dependências

```mermaid
flowchart LR
    Cliente[Cliente externo] -->|HTTP local / HTTP ou HTTPS na borda| Gateway[Gateway / YARP]
    Gateway -->|cinco rotas públicas aprovadas| Identidade[API Identidade]
    Identidade -->|HTTP síncrono direto; JWT de serviço RS256| Usuarios[API Usuarios]
    Usuarios -->|GET JWKS direto; HTTPS fora de Development| Identidade
    Identidade --> DBI[(MySQL 8.4 - banco identidade)]
    Usuarios --> DBU[(MySQL 8.4 - banco usuarios)]
    Identidade --> Outbox[(Caixa de saída transacional no banco Identidade)]
    Outbox -->|BackgroundService + tentativas/reprocessamento| Identidade
```

O Gateway recebe as requisições externas e encaminha somente os cinco caminhos/métodos listados na seção HTTP para a Identidade. Não há rota do Gateway para Usuarios nem para o JWKS. A Identidade chama Usuarios diretamente em `POST /api/v1/usuarios`; essa comunicação **não passa pelo Gateway**. Usuarios consulta o JWKS diretamente na Identidade para validar o token de serviço.

Identidade e Usuarios são processos e ciclos de vida independentes. Cada qual possui seu próprio banco lógico MySQL e migrations EF Core. Não compartilham tabelas nem consultam diretamente o banco alheio. A caixa de saída (Outbox) reside no banco de Identidade; não existe broker separado para esse fluxo. O Gateway não possui persistência nem banco próprio. Não foram encontrados usos implementados de RabbitMQ, Redis ou S3.

No cadastro, a Identidade grava identidade, idempotência e evento da Outbox na mesma transação do próprio banco. Faz até duas tentativas HTTP síncronas no total; se Usuarios continuar indisponível, o registro fica `Pendente` e o `BackgroundService` consulta a Outbox a cada 30 segundos, respeitando backoff e concessões persistidas. A chave de idempotência do cadastro tem validade inicial de 24 horas; cadastros ainda pendentes continuam protegidos após esse prazo. O segredo de consulta é material separado.

## 3. Ferramentas e versões

| Ferramenta | Para que serve | Versão indicada pelo workspace | Verificação PowerShell |
|---|---|---|---|
| Windows PowerShell ou PowerShell 7 | Comandos e variáveis locais | PowerShell 5.1+; alguns parâmetros opcionais deste guia são para PowerShell 7 | `$PSVersionTable.PSVersion` |
| .NET SDK | Build, execução, testes e migrations | **10.0.400** está fixado em `Gateway/global.json`; projetos usam `net10.0`. `rollForward: latestFeature` permite feature band posterior compatível | `dotnet --info`; `dotnet --list-sdks` |
| .NET EF tool | Aplicar migrations | `dotnet-ef` **10.0.12** nos projetos EF Core 10.0.12 | `dotnet ef --version` ou `dotnet tool run dotnet-ef --version` |
| Docker Desktop com Linux containers | MySQL local e imagens de serviço | Docker Engine compatível com imagens `mysql:8.4`, `mcr.microsoft.com/dotnet/sdk:10.0` e `aspnet:10.0` | `docker version`; `docker info` |
| Docker Compose | Compose v2 usado pelos arquivos `docker-compose.yml` | Compose plugin v2 | `docker compose version` |
| MySQL | Persistência das APIs Identidade e Usuarios | MySQL **8.4**, indicado pelos três Compose locais | `docker exec -it mysql-identidade mysql --version` (idem `mysql-usuarios`) |
| OpenSSL | Gerar PEM RSA, HMAC aleatório e certificado PKCS#12 local | OpenSSL com suporte a `genpkey`, `rand`, `req` e `pkcs12`; a versão não está fixada nos projetos | `openssl version` |
| Git | Obter/atualizar o workspace | Não há versão mínima fixada | `git --version` |
| kubectl / kind / Istio | Somente para o exercício posterior de Kubernetes/Istio | **Nenhuma versão está fixada** nos manifestos; selecione versões compatíveis entre si e com o cluster de estudo | `kubectl version --client`; `kind version`; `istioctl version` |

O projeto não declara uma versão mínima de Docker Desktop, MySQL CLI separado ou OpenSSL. Docker Desktop fornece Engine/Compose e o container MySQL contém `mysql`/`mysqladmin`. Para verificar OpenSSL e Docker Desktop, instale-os e reabra o PowerShell se os comandos ainda não estiverem no `PATH`.

## 4. Bancos e infraestrutura local

### 4.1. Bancos efetivamente requeridos

| Serviço proprietário | SGBD / versão | Banco lógico | Porta host sugerida | Conta de aplicação |
|---|---|---|---:|---|
| Identidade | MySQL 8.4 | `identidade` | `13306` | `MYSQL_USER` no Compose de Identidade; conexão da API usa `ConnectionStrings__Identidade` |
| Usuarios | MySQL 8.4 | `usuarios` | `13307` | `USUARIOS_MYSQL_USER` no Compose de Usuarios; conexão da API usa `ConnectionStrings__Usuarios` |
| Gateway | Nenhum | Nenhum | — | — |

Os dois bancos podem residir na mesma instalação de MySQL, mas o arranjo documentado mais simples isola instâncias/volumes por Compose. Migrations criam as tabelas, não a instância MySQL nem o database lógico. As APIs não executam migrations no startup.

Ambas as Infraestruturas usam EF Core 10 e o provedor Oracle Connector/NET `MySql.EntityFrameworkCore` 10.0.12; MySQL 8.4 é a versão declarada pelos Compose.

### 4.2. Iniciar somente os bancos para executar as três APIs no host

Para desenvolvimento integrado, a abordagem abaixo mantém os três processos .NET no Windows. Assim, os endereços loopback exigidos pelo modo HTTP local continuam válidos; os Compose individuais não formam uma rede comum.

Em um PowerShell, defina credenciais descartáveis apenas para esta sessão e inicie dois containers MySQL persistentes:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro'
$env:MYSQL_IDENTIDADE_USER = 'cadastro_identidade'
$env:MYSQL_IDENTIDADE_PASSWORD = (openssl rand -hex 24)
$env:MYSQL_IDENTIDADE_ROOT_PASSWORD = (openssl rand -hex 24)
$env:MYSQL_USUARIOS_USER = 'cadastro_usuarios'
$env:MYSQL_USUARIOS_PASSWORD = (openssl rand -hex 24)
$env:MYSQL_USUARIOS_ROOT_PASSWORD = (openssl rand -hex 24)

docker run --name mysql-identidade --restart unless-stopped -e MYSQL_DATABASE=identidade -e MYSQL_USER=$env:MYSQL_IDENTIDADE_USER -e MYSQL_PASSWORD=$env:MYSQL_IDENTIDADE_PASSWORD -e MYSQL_ROOT_PASSWORD=$env:MYSQL_IDENTIDADE_ROOT_PASSWORD -p 127.0.0.1:13306:3306 -v dados-mysql-identidade:/var/lib/mysql -d mysql:8.4
docker run --name mysql-usuarios --restart unless-stopped -e MYSQL_DATABASE=usuarios -e MYSQL_USER=$env:MYSQL_USUARIOS_USER -e MYSQL_PASSWORD=$env:MYSQL_USUARIOS_PASSWORD -e MYSQL_ROOT_PASSWORD=$env:MYSQL_USUARIOS_ROOT_PASSWORD -p 127.0.0.1:13307:3306 -v dados-mysql-usuarios:/var/lib/mysql -d mysql:8.4
docker ps --filter 'name=mysql-identidade' --filter 'name=mysql-usuarios'
```

Resultado esperado: dois containers `Up`. A inicialização pode levar alguns segundos. Confira logs e prontidão do servidor:

```powershell
docker logs mysql-identidade
docker logs mysql-usuarios
docker exec mysql-identidade mysqladmin ping -h 127.0.0.1
docker exec mysql-usuarios mysqladmin ping -h 127.0.0.1
```

Em uma sessão PowerShell separada, credenciais geradas na primeira sessão não existem; reobtenha-as de um gerenciador local seguro ou mantenha os comandos de provisionamento, migrations e configuração na mesma sessão. Para APIs executadas em terminais distintos, reconfigure as variáveis no terminal de cada uma usando os valores guardados fora do workspace. Para evitar senhas em argumentos de processos, prefira login interativo `docker exec -it mysql-identidade mysql -uroot -p` e digite a senha no prompt. O comando `docker run` acima é uma receita local de estudo, não uma recomendação para produção.

Para reconfigurar uma credencial de aplicação em outro terminal sem exibi-la enquanto digita, use o valor que guardou com segurança na criação do banco:

```powershell
$env:MYSQL_IDENTIDADE_USER = 'cadastro_identidade'
$senhaSegura = Read-Host 'Senha local da conta cadastro_identidade' -AsSecureString
$env:MYSQL_IDENTIDADE_PASSWORD = [System.Net.NetworkCredential]::new('', $senhaSegura).Password
```

Para o segundo database, use `MYSQL_USUARIOS_USER`, `MYSQL_USUARIOS_PASSWORD` e `cadastro_usuarios` no mesmo padrão. Variáveis `$env:` valem somente para o processo/terminal atual.

O entrypoint oficial cria o database e usuário informados **somente quando o volume está vazio**. Se o database já existir numa instância externa, crie as contas e permissões de forma administrativa. Exemplo SQL para uma instalação vazia (troque a senha por uma gerada localmente):

```sql
CREATE DATABASE identidade CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_as_ci;
CREATE USER 'cadastro_identidade'@'%' IDENTIFIED BY 'senha-local-gerada';
GRANT ALL PRIVILEGES ON identidade.* TO 'cadastro_identidade'@'%';

CREATE DATABASE usuarios CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_as_ci;
CREATE USER 'cadastro_usuarios'@'%' IDENTIFIED BY 'outra-senha-local-gerada';
GRANT ALL PRIVILEGES ON usuarios.* TO 'cadastro_usuarios'@'%';
```

As migrations requerem permissão de criar/alterar tabelas, índices e constraints no respectivo database. Para uso normal, a aplicação precisa ler/escrever no próprio database. Não conceda acesso de uma conta ao database do outro serviço.

### 4.3. Aplicar e verificar migrations

No primeiro uso da Identidade, configure a connection string e aplique as migrations (seis migrations versionadas na Infraestrutura):

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Identidade'
$env:ConnectionStrings__Identidade = "Server=localhost;Port=13306;Database=identidade;User=$env:MYSQL_IDENTIDADE_USER;Password=$env:MYSQL_IDENTIDADE_PASSWORD"
dotnet tool install --global dotnet-ef --version 10.0.12
dotnet ef database update --project 'codigo-fonte\Identidade.Infraestrutura\Identidade.Infraestrutura.csproj' --startup-project 'codigo-fonte\Identidade.Infraestrutura\Identidade.Infraestrutura.csproj' --context ContextoIdentidade
```

Se `dotnet-ef` 10.0.12 já estiver instalado, não repita `install`; valide com `dotnet ef --version`. A fábrica de design-time `FabricaContextoIdentidade` lê exatamente `ConnectionStrings__Identidade`.

No Usuarios, o repositório tem `dotnet-tools.json` que fixa `dotnet-ef` 10.0.12:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Usuarios'
dotnet tool restore
$env:ConnectionStrings__Usuarios = "Server=localhost;Port=13307;Database=usuarios;User=$env:MYSQL_USUARIOS_USER;Password=$env:MYSQL_USUARIOS_PASSWORD"
dotnet tool run dotnet-ef database update --project 'codigo-fonte\Usuarios.Infraestrutura\Usuarios.Infraestrutura.csproj' --startup-project 'codigo-fonte\Usuarios.Infraestrutura\Usuarios.Infraestrutura.csproj' --context ContextoUsuarios
```

Usuarios tem uma migration inicial. Em ambos os comandos, saída sem erro indica que a ferramenta aplicou migrations; confirme adicionalmente `/health/ready` após subir cada API. Readiness consulta conexão, migrations pendentes e estrutura esperada; retorna HTTP 503 enquanto faltar migration. Para examinar diretamente o histórico, conecte-se ao database proprietário e consulte `__EFMigrationsHistory`. Não execute `database drop` nem apague volumes para solucionar migrations pendentes.

## 5. Segredos, certificados e chaves

### 5.1. O que precisa ser gerado

| Material | Consumidor/finalidade | Formato e requisito |
|---|---|---|
| Chave HMAC de impressão digital do cadastro | Identidade; HMAC-SHA-256 da solicitação canônica para validar repetição de uma chave de idempotência | Base64 de pelo menos 32 bytes; uma chave estável `v1` |
| PFX de proteção de dados | Identidade; protege o key ring do ASP.NET Data Protection e os segredos de consulta protegidos | PKCS#12 contendo chave privada, vigente; caminho e senha obrigatórios. Preserve o PFX e o key ring: substituição pode tornar material persistido ilegível |
| RSA privada de token de acesso | Identidade; assina JWT de acesso RS256 | PEM RSA privada, no mínimo 2048 bits; `Kid` único |
| RSA privada de autenticação serviço-a-serviço | Identidade; assina JWT curto que autoriza `perfis:criar` em Usuarios | PEM RSA privada, no mínimo 2048 bits; `Kid` único |
| Senhas de MySQL | Contas locais de aplicação e root local | Apenas para os bancos de estudo; fora do repositório |

Usuarios não guarda chave privada nem emite JWT. Consome, pela configuração `AutenticacaoServico__EnderecoJwks`, as chaves públicas do endpoint da Identidade. O JWKS atual agrega ambas as chaves públicas (token de serviço e token de acesso); o endpoint não publica parâmetros privados. A integração exige alinhamento exato de emissor, audiência, `sub`/cliente, algoritmo RS256 e `kid` entre os serviços.

### 5.2. Gerar arquivos locais sem escrever no workspace

Este exemplo gera o material criptográfico na pasta `%LOCALAPPDATA%\AplicacaoCadastro\Identidade\segredos`. Execute no mesmo PowerShell que usará para configurar/rodar Identidade. `openssl` deve estar no `PATH`.

```powershell
$diretorioSegredos = Join-Path $env:LOCALAPPDATA 'AplicacaoCadastro\Identidade\segredos'
New-Item -ItemType Directory -Force -Path $diretorioSegredos | Out-Null

$env:IDENTIDADE_HMAC_V1 = (openssl rand -base64 32)
$env:IDENTIDADE_CERTIFICADO_PROTECAO_SENHA = (openssl rand -hex 32)
openssl req -x509 -newkey rsa:2048 -keyout (Join-Path $diretorioSegredos 'protecao.key') -out (Join-Path $diretorioSegredos 'protecao.crt') -days 365 -nodes -subj '/CN=Identidade local'
if ($LASTEXITCODE -ne 0) { throw 'Falha ao gerar certificado local de proteção de dados.' }
openssl pkcs12 -export -out (Join-Path $diretorioSegredos 'protecao.pfx') -inkey (Join-Path $diretorioSegredos 'protecao.key') -in (Join-Path $diretorioSegredos 'protecao.crt') -passout "pass:$env:IDENTIDADE_CERTIFICADO_PROTECAO_SENHA"
if ($LASTEXITCODE -ne 0) { throw 'Falha ao exportar o certificado PFX local.' }
Remove-Item -LiteralPath (Join-Path $diretorioSegredos 'protecao.key'), (Join-Path $diretorioSegredos 'protecao.crt')

openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out (Join-Path $diretorioSegredos 'token-acesso-privada.pem')
openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out (Join-Path $diretorioSegredos 'servico-usuarios-privada.pem')
Get-ChildItem -LiteralPath $diretorioSegredos -File | Select-Object Name, Length
```

Resultado esperado após a remoção temporária: dois PEM privados e um PFX. Os arquivos privados nunca devem ser adicionados ao workspace, a imagem ou ao Git. Proteja a pasta com permissões do Windows e mantenha backup seguro do material persistente. Não regenere esses arquivos a cada execução: o cadastro e os tokens já emitidos dependem das chaves anteriores.

Os `Kid` são identificadores públicos, não segredos. Exemplo local estável para essa instalação: `token-acesso-local-v1` e `servico-usuarios-local-v1`. Não reutilize esses IDs para outro par. Se trocar par/chave, faça rotação coordenada e publique chave anterior durante a validade dos tokens e operações pendentes.

### 5.3. Data Protection e armazenamento local

O serviço exige `ProtecaoDados:NomeAplicacao`, `ProtecaoDados:Certificado:Caminho` e `ProtecaoDados:Certificado:Senha` ao iniciar. Em Development, o key ring é persistido em `%LOCALAPPDATA%\AplicacaoCadastro\Identidade\ChavesProtecao` (ou em `ProtecaoDados__DiretorioChavesLocal`). Em ambiente não Development, fica no banco de Identidade. O PFX atual protege as chaves desse key ring.

O `segredoConsulta` do cadastro é aleatório, é retornado somente na criação e é necessário para consultar o status. A Identidade armazena verificador e material protegido; não use o segredo de consulta como `Idempotency-Key`.

## 6. Inventário de configuração/variáveis

No .NET, `:` em uma chave de configuração hierárquica vira `__` em variável de ambiente. Exemplo: `ConnectionStrings:Identidade` → `ConnectionStrings__Identidade`; `Proxies:EnderecosConfiaveis:0` → `Proxies__EnderecosConfiaveis__0`. Em produção, variáveis de ambiente sobrepõem `appsettings.json`. O workspace não configura `UserSecretsId` nos projetos, portanto `dotnet user-secrets` não é a opção pronta para guardar estes segredos; use variáveis somente na sessão local ou o mecanismo externo do ambiente.

`Obrigatória` indica exigência de inicialização ou do fluxo apontado; quando o código define fallback, o fallback é explicitado. Padrões `__{índice}__`/`__{versão}` aceitam segmentos repetidos. As contagens ao final desta seção contam cada configuração ou padrão uma vez, não cada elemento de lista.

### 6.1. Gateway — 10 configurações do processo

| Variável de ambiente | Obrigatória? | Finalidade / exemplo local | Origem / padrão |
|---|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | Não; recomendado `Development` local | Ambiente ASP.NET | Compose define `Development`; fora do Compose, perfil `launchSettings.json` |
| `ASPNETCORE_HTTP_PORTS` | Não, mas define a porta do container | `8080` em Docker/Kubernetes | Dockerfile/Compose/manifests |
| `AllowedHosts` | Produção: sim; Development/Testing: não | `localhost;127.0.0.1` | `appsettings.json`; wildcard rejeitado fora de Development/Testing |
| `Proxies__EnderecosConfiaveis__{índice}` | Não | IP/CIDR do proxy realmente confiável | Padrão lista vazia; forwarded headers não são processados sem proxy confiável |
| `ReverseProxy__Routes__{rota}__...` | Configuração estática; não alterar por ambiente | Rotas e transforms do JSON do Gateway | Validador exige exatamente cinco rotas, caminhos/métodos aprovados e destino Identidade |
| `ReverseProxy__Clusters__identidade__Destinations__identidade__Address` | Sim | `http://localhost:5121/` | Development JSON; URL absoluta HTTP(S), sem credenciais e com `/` final |
| `ReverseProxy__Clusters__identidade__HttpRequest__ActivityTimeout` | Sim | `00:01:00` | JSON; deve ser positivo |
| `Logging__LogLevel__Default` | Não | `Information` | appsettings |
| `Logging__LogLevel__Microsoft.AspNetCore` | Não | `Warning` | appsettings |
| `Logging__LogLevel__Yarp` | Não | `Warning` | appsettings |

O Compose do Gateway também aceita `GATEWAY_PORTA_HOST` (8080), `GATEWAY_ALLOWED_HOSTS` (`localhost;127.0.0.1`) e `GATEWAY_IDENTIDADE_ENDERECO` (`http://host.docker.internal:5121/`). São variáveis de interpolação Compose, não chaves diretamente lidas pelo código. Sem segredo no Gateway.

### 6.2. Identidade — 52 configurações do processo

| Variável de ambiente | Obrigatória? | Finalidade / valor local ou fallback | Origem / observação |
|---|---|---|---|
| `ConnectionStrings__Identidade` | Sim | MySQL `identidade`; host local `localhost:13306` | `appsettings.json` traz apenas localhost/3306/database, sem usuário/senha; sobrescrever |
| `ASPNETCORE_ENVIRONMENT` | Não; `Development` para o guia | Development habilita HTTP local, OpenAPI e key ring local | Launch profile |
| `ASPNETCORE_HTTP_PORTS` | Não | `8080` no container | Docker/manifests; host usa launch profile |
| `AllowedHosts` | Fora de Development: host específico | `localhost;127.0.0.1` | appsettings; não usar `*` fora de Development |
| `Cors__OrigensPermitidas__{índice}` | Não; padrão vazio | Origens que chamam a API em navegador | appsettings; vazio não concede origem explícita |
| `Proxies__EnderecosConfiaveis__{índice}` | Não | IP/CIDR proxy conhecido | Padrão vazio; encaminhamento limitado a um salto e headers simétricos |
| `Seguranca__ImpressaoDigital__ChaveBase64` | Sim | `IDENTIDADE_HMAC_V1` gerada acima | Base64, ao menos 256 bits; equivale à chave v1 legada |
| `Seguranca__ImpressaoDigital__VersaoChaveAtiva` | Não | `v1` | Default v1 |
| `Seguranca__ImpressaoDigital__ChavesBase64__{versão}` | Para versões adicionais | HMAC Base64 por versão, por exemplo `v2` | Rotação coordenada; manter chaves antigas para registros pendentes/retidos |
| `ProtecaoDados__NomeAplicacao` | Sim | `Identidade` | Nome de aplicação comum entre réplicas |
| `ProtecaoDados__DiretorioChavesLocal` | Não | `%LOCALAPPDATA%\AplicacaoCadastro\Identidade\ChavesProtecao` | Default calculado em Development |
| `ProtecaoDados__Certificado__Caminho` | Sim | caminho do `protecao.pfx` | Arquivo PFX com chave privada vigente |
| `ProtecaoDados__Certificado__Senha` | Sim | senha gerada do PFX | Segredo externo |
| `ProtecaoDados__CertificadosAnteriores__{índice}__Caminho` | Apenas durante rotação | PFX antigo | Necessário para descriptografar chaves antigas |
| `ProtecaoDados__CertificadosAnteriores__{índice}__Senha` | Apenas durante rotação | Senha do PFX antigo | Deve acompanhar cada certificado anterior |
| `Usuarios__EnderecoBase` | Para cadastro/Outbox | `http://localhost:5105` | Obrigatório quando integração é utilizada; serviço chamado diretamente |
| `Usuarios__PermitirHttpLocal` | HTTP: sim | `true` somente Development + loopback | Default `false`; HTTP fora dessas condições falha validação |
| `Usuarios__TempoLimiteSegundos` | Não | `10` | Default 10; timeout do cliente HTTP |
| `Usuarios__Autenticacao__Emissor` | Para integração/JWKS | Exemplo `Identidade-Servico-Local` | Obrigatório ao assinar JWT de serviço |
| `Usuarios__Autenticacao__Audiencia` | Para integração/JWKS | Exemplo `Usuarios-API` | Obrigatório ao assinar JWT de serviço |
| `Usuarios__Autenticacao__ClienteId` | Para integração/JWKS | Exemplo `identidade-servico-local` | `sub` autorizado por Usuarios |
| `Usuarios__Autenticacao__DuracaoTokenSegundos` | Não | `300` | Padrão 300; intervalo aceito 1–300 |
| `Usuarios__Autenticacao__ChavePrivada__CaminhoArquivo` | Para integração/JWKS | caminho de `servico-usuarios-privada.pem` | RSA privada PEM, mínimo 2048 bits |
| `Usuarios__Autenticacao__ChavePrivada__Kid` | Para integração/JWKS | `servico-usuarios-local-v1` | Identificador único publicado no JWKS |
| `Usuarios__Autenticacao__ChavesPublicasAnteriores__{índice}__Kid` | Só em rotação | `kid` anterior | Precisa combinar com arquivo público anterior |
| `Usuarios__Autenticacao__ChavesPublicasAnteriores__{índice}__CaminhoArquivo` | Só em rotação | PEM contendo somente chave pública | PEM privado é rejeitado |
| `Autenticacao__TokenAcesso__Emissor` | Não | `Identidade` | Fallback do código; validação JWT também usa este valor |
| `Autenticacao__TokenAcesso__Audiencia` | Não | `AplicacaoCadastro` | Fallback do código |
| `Autenticacao__TokenAcesso__DuracaoSegundos` | Não | `900` | Default 900, máximo 900 |
| `Autenticacao__TokenAcesso__ChavePrivada__CaminhoArquivo` | Para login/JWKS | caminho de `token-acesso-privada.pem` | RSA privada PEM, mínimo 2048 bits |
| `Autenticacao__TokenAcesso__ChavePrivada__Kid` | Para login/JWKS | `token-acesso-local-v1` | `kid` exclusivo |
| `Autenticacao__TokenAcesso__ChavesPublicasAnteriores__{índice}__Kid` | Só em rotação | `kid` anterior | Publicado durante validação de tokens antigos |
| `Autenticacao__TokenAcesso__ChavesPublicasAnteriores__{índice}__CaminhoArquivo` | Só em rotação | PEM somente público | Chaves que já não assinam tokens |
| `Autenticacao__TokenRenovacao__DuracaoDias` | Não | `7` | Default 7, máximo 7; refresh token opaco é persistido como hash |
| `CaixaSaida__TentativasSincronas` | Não | `2` | Default 2, permitido 1–2 |
| `CaixaSaida__IntervaloConsultaSegundos` | Não | `30` | Período do BackgroundService |
| `CaixaSaida__IntervaloInicialSegundos` | Não | `5` | Backoff inicial |
| `CaixaSaida__FatorCrescimento` | Não | `2` | Fator do backoff, >= 1 |
| `CaixaSaida__IntervaloMaximoMinutos` | Não | `15` | Limite do backoff |
| `CaixaSaida__JitterHabilitado` | Não | `true` | Variação aleatória no backoff |
| `CaixaSaida__DuracaoConcessaoSegundos` | Não | `45` | Lease persistido no banco |
| `CaixaSaida__IntervaloRenovacaoConcessaoSegundos` | Não | `15` | Deve ser menor que a concessão |
| `CaixaSaida__MaximoEventosPorCiclo` | Não | `20` | Tamanho máximo do lote |
| `LimitesRequisicoes__JanelaSegundos` | Não | `60` | Limites globais persistidos no MySQL |
| `LimitesRequisicoes__CadastrosPorJanela` | Não | `10` | Default 10 |
| `LimitesRequisicoes__AutenticacoesPorJanela` | Não | `5` | Default 5 |
| `LimitesRequisicoes__ConsultasCadastroPorJanela` | Não | `10` | Default 10 |
| `LimitesRequisicoes__OperacoesRefreshPorJanela` | Não | `10` | Default 10 |
| `LimitesRequisicoes__TempoLimiteSegundos` | Não | `3` | Default 3; máximo 10 |
| `VerificacoesSaude__TempoLimiteSegundos` | Não | `3` | Default 3; permitido 1–10 |
| `Logging__LogLevel__Default` | Não | `Information` | appsettings |
| `Logging__LogLevel__Microsoft.AspNetCore` | Não | `Warning` | appsettings |

O Compose de Identidade usa variáveis de interpolação adicionais: `MYSQL_USER`, `MYSQL_PASSWORD`, `MYSQL_ROOT_PASSWORD`, `MYSQL_PORT_HOST`, `IDENTIDADE_ALLOWED_HOSTS`, `IDENTIDADE_IMPRESSAO_DIGITAL_CHAVE`, `IDENTIDADE_CERTIFICADO_PROTECAO_ARQUIVO`, `IDENTIDADE_CERTIFICADO_PROTECAO_SENHA`, `IDENTIDADE_PORTA_HOST`, `IDENTIDADE_CHAVE_TOKEN_ACESSO_ARQUIVO`, `IDENTIDADE_TOKEN_ACESSO_KID`, `USUARIOS_ENDERECO_BASE`, `USUARIOS_EMISSOR`, `USUARIOS_AUDIENCIA`, `USUARIOS_CLIENTE_ID`, `IDENTIDADE_CHAVE_SERVICO_USUARIOS_ARQUIVO` e `USUARIOS_CHAVE_SERVICO_KID`. Valores obrigatórios sem default são validados pelo próprio Compose.

### 6.3. Usuarios — 22 configurações do processo

| Variável de ambiente | Obrigatória? | Finalidade / valor local ou default | Origem / observação |
|---|---|---|---|
| `ConnectionStrings__Usuarios` | Sim | `localhost:13307`, database `usuarios` | app não tem connection string padrão; necessária no startup |
| `ASPNETCORE_ENVIRONMENT` | Não; `Development` local | Permite HTTP JWKS apenas com opt-in e destino loopback | Launch profile/Compose |
| `ASPNETCORE_HTTP_PORTS` | Não | `8080` no container | Docker/Compose |
| `ASPNETCORE_HTTPS_PORT` | Não; usado no manifesto | `8443` | ConfigMap Kubernetes de Usuarios |
| `AllowedHosts` | Fora de Development: sim, específicos | `localhost;127.0.0.1` para host local | Development dispensa validação adicional; produção rejeita wildcard |
| `Proxies__EnderecosConfiaveis__{índice}` | Não | IP/CIDR confiável | Default vazio; forwarded headers só de peers configurados |
| `AutenticacaoServico__Emissor` | Sim | O mesmo `Usuarios__Autenticacao__Emissor` da Identidade | `iss` esperado no token serviço |
| `AutenticacaoServico__Audiencia` | Sim | O mesmo `Usuarios__Autenticacao__Audiencia` da Identidade | `aud` esperado |
| `AutenticacaoServico__ClienteId` | Sim | O mesmo `Usuarios__Autenticacao__ClienteId` da Identidade | `sub` autorizado; política também exige scope `perfis:criar` |
| `AutenticacaoServico__EnderecoJwks` | Sim | `http://localhost:5121/.well-known/jwks.json` no fluxo host Development | HTTPS fora de Development; HTTP exige opt-in e URI loopback |
| `AutenticacaoServico__PermitirHttpLocal` | HTTP: sim | `true` somente no Development local | Default `false` |
| `AutenticacaoServico__TempoLimiteJwksSegundos` | Não | `5` | Default 5; permitido 1–10 |
| `AutenticacaoServico__RetryAfterSegundos` | Não | `5` | Default 5; permitido 1–60 |
| `AutenticacaoServico__ToleranciaRelogioSegundos` | Não | `60` | Default 60; permitido 0–120 |
| `VerificacoesSaude__TempoLimiteSegundos` | Não | `3` | Default 3; permitido 1–10 |
| `Kestrel__Endpoints__Http__Url` | Só deployment com endpoint Kestrel definido | `http://+:8080` no manifesto | Configuração de transporte |
| `Kestrel__Endpoints__Https__Url` | Só HTTPS do manifesto | `https://+:8443` | Certificado PFX montado separadamente |
| `Kestrel__Endpoints__Https__Certificate__Path` | Só HTTPS do manifesto | `/run/secrets/usuarios-api-cert.pfx` | Caminho no ConfigMap |
| `Kestrel__Endpoints__Https__Certificate__Password` | Só HTTPS do manifesto | Secret `CertificadoTlsSenha` | Não há segredo versionado |
| `Logging__LogLevel__Default` | Não | `Information` | appsettings |
| `Logging__LogLevel__Microsoft.AspNetCore` | Não | `Warning` | appsettings |
| `Logging__Console__IncludeScopes` | Não | `true` | appsettings; habilita scopes no console |

O Compose de Usuarios usa as variáveis de interpolação `USUARIOS_MYSQL_USER`, `USUARIOS_MYSQL_PASSWORD`, `USUARIOS_MYSQL_ROOT_PASSWORD`, `USUARIOS_MYSQL_PORT_HOST`, `USUARIOS_ALLOWED_HOSTS`, `USUARIOS_PORTA_HOST`, `USUARIOS_AUTENTICACAO_EMISSOR`, `USUARIOS_AUTENTICACAO_AUDIENCIA`, `USUARIOS_AUTENTICACAO_CLIENTE_ID`, `USUARIOS_AUTENTICACAO_ENDERECO_JWKS`, `USUARIOS_TEMPO_LIMITE_JWKS_SEGUNDOS`, `USUARIOS_RETRY_AFTER_SEGUNDOS`, `USUARIOS_TOLERANCIA_RELOGIO_SEGUNDOS` e `USUARIOS_PROXIES_CONFIAVEIS`.

## 7. Preparação completa do ambiente local

### 7.1. Verificar ferramentas e bancos

Em uma janela PowerShell, execute os comandos de versão da seção 3. O SDK 10.0.400 é selecionado automaticamente ao executar `dotnet` dentro de `Gateway`; Identidade e Usuarios continuam requerendo SDK compatível com `net10.0`. Não instalar outra versão se `dotnet --list-sdks` já mostrar SDK 10.

Inicie os dois MySQL da seção 4.2 e aplique migrations conforme 4.3. Não execute os containers das APIs pelos Compose se estiver seguindo o fluxo integrado de três processos locais.

### 7.2. Configurar Identidade para host local

Para reduzir reentrada, execute as seções 4.2, 4.3, 5.2 e 7.2 na mesma sessão PowerShell. Assim, os valores gerados em memória, os caminhos locais e as variáveis de conexão permanecem disponíveis; mantenha as senhas em gerenciador seguro para reconfigurá-las em outra sessão. Depois de gerar os arquivos PFX/PEM:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Identidade'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__Identidade = "Server=localhost;Port=13306;Database=identidade;User=$env:MYSQL_IDENTIDADE_USER;Password=$env:MYSQL_IDENTIDADE_PASSWORD"
$env:AllowedHosts = 'localhost;127.0.0.1'
$env:Seguranca__ImpressaoDigital__ChaveBase64 = $env:IDENTIDADE_HMAC_V1
$env:ProtecaoDados__NomeAplicacao = 'Identidade'
$env:ProtecaoDados__Certificado__Caminho = Join-Path $diretorioSegredos 'protecao.pfx'
$env:ProtecaoDados__Certificado__Senha = $env:IDENTIDADE_CERTIFICADO_PROTECAO_SENHA
$env:Autenticacao__TokenAcesso__ChavePrivada__CaminhoArquivo = Join-Path $diretorioSegredos 'token-acesso-privada.pem'
$env:Autenticacao__TokenAcesso__ChavePrivada__Kid = 'token-acesso-local-v1'
$env:Usuarios__EnderecoBase = 'http://localhost:5105'
$env:Usuarios__PermitirHttpLocal = 'true'
$env:Usuarios__TempoLimiteSegundos = '10'
$env:Usuarios__Autenticacao__Emissor = 'Identidade-Servico-Local'
$env:Usuarios__Autenticacao__Audiencia = 'Usuarios-API'
$env:Usuarios__Autenticacao__ClienteId = 'identidade-servico-local'
$env:Usuarios__Autenticacao__DuracaoTokenSegundos = '300'
$env:Usuarios__Autenticacao__ChavePrivada__CaminhoArquivo = Join-Path $diretorioSegredos 'servico-usuarios-privada.pem'
$env:Usuarios__Autenticacao__ChavePrivada__Kid = 'servico-usuarios-local-v1'
$env:CaixaSaida__IntervaloConsultaSegundos = '30'
```

Os valores emissor, audiência e cliente são exemplos locais coordenados; use os mesmos valores nas configurações do Usuarios logo abaixo. Caminhos PEM e PFX devem existir antes de iniciar. Com o banco já migrado, inicie Identidade no primeiro terminal:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Identidade'
dotnet run --project 'codigo-fonte\Identidade.API\Identidade.API.csproj' --launch-profile http
```

Perfil HTTP usa `http://localhost:5121`. OpenAPI Development: `http://localhost:5121/openapi/v1.json`.

### 7.3. Configurar e iniciar Usuarios

Abra segundo terminal PowerShell. Reinsira a senha local de `cadastro_usuarios` de modo oculto; use o mesmo valor gerado ao provisionar o database na seção 4.2:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Usuarios'
$env:MYSQL_USUARIOS_USER = 'cadastro_usuarios'
$senhaSegura = Read-Host 'Senha local da conta cadastro_usuarios' -AsSecureString
$env:MYSQL_USUARIOS_PASSWORD = [System.Net.NetworkCredential]::new('', $senhaSegura).Password
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__Usuarios = "Server=localhost;Port=13307;Database=usuarios;User=$env:MYSQL_USUARIOS_USER;Password=$env:MYSQL_USUARIOS_PASSWORD"
$env:AllowedHosts = 'localhost;127.0.0.1'
$env:AutenticacaoServico__Emissor = 'Identidade-Servico-Local'
$env:AutenticacaoServico__Audiencia = 'Usuarios-API'
$env:AutenticacaoServico__ClienteId = 'identidade-servico-local'
$env:AutenticacaoServico__EnderecoJwks = 'http://localhost:5121/.well-known/jwks.json'
$env:AutenticacaoServico__PermitirHttpLocal = 'true'
$env:AutenticacaoServico__TempoLimiteJwksSegundos = '5'
$env:AutenticacaoServico__RetryAfterSegundos = '5'
$env:AutenticacaoServico__ToleranciaRelogioSegundos = '60'
dotnet run --project 'codigo-fonte\Usuarios.API\Usuarios.API.csproj' --launch-profile http
```

Perfil HTTP usa `http://localhost:5105`; OpenAPI Development: `http://localhost:5105/openapi/v1.json`. A configuração `PermitirHttpLocal` de Usuarios existe no código, embora não esteja no Compose de Usuarios; ela precisa ser definida explicitamente para esse fluxo host-local HTTP.

**Atenção:** tokens de serviço só serão aceitos se a Identidade usar os mesmos issuer/audience/client, chave correspondente ao `kid` publicado e o endpoint JWKS responder. O endpoint de criação exige JWT RS256 válido e `Idempotency-Key` GUID formato D.

### 7.4. Iniciar o Gateway

Abra terceiro terminal PowerShell:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Gateway'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:AllowedHosts = 'localhost;127.0.0.1'
$env:ReverseProxy__Clusters__identidade__Destinations__identidade__Address = 'http://localhost:5121/'
dotnet run --project 'codigo-fonte\Gateway.API\Gateway.API.csproj' --launch-profile http
```

O launch profile do Gateway usa `http://localhost:5110`. Os endpoints externos passam a ser testados em `http://localhost:5110`; YARP tem timeout de atividade de 60 segundos. O Gateway não verifica prontidão do destino remoto nos health checks.

## 8. Ordem e validação dos serviços

1. Confirmar SDK, Docker Engine, Compose e OpenSSL.
2. Iniciar MySQL 8.4 de Identidade e MySQL 8.4 de Usuarios.
3. Criar database/conta (automático pelo entrypoint MySQL em volume vazio; SQL administrativo se necessário).
4. Aplicar migrations EF Core de ambos os bancos.
5. Gerar uma vez PFX, HMAC e duas chaves RSA privadas; não sobrescrever material persistente.
6. Configurar chaves e settings locais da Identidade; iniciar Identidade.
7. Conferir Identidade liveness, readiness e JWKS.
8. Configurar Usuarios com os mesmos claims de serviço e URL JWKS loopback; iniciar Usuarios.
9. Conferir Usuarios liveness/readiness e endpoint OpenAPI.
10. Iniciar Gateway com destino HTTP local da Identidade.
11. Conferir health de Gateway.
12. Executar cadastro, consultar status e confirmar Outbox/perfil; só então testar autenticação, renovação e revogação.

Health local por processo:

```powershell
Invoke-WebRequest 'http://localhost:5121/health/live' -UseBasicParsing
Invoke-WebRequest 'http://localhost:5121/health/ready' -UseBasicParsing
Invoke-WebRequest 'http://localhost:5105/health/live' -UseBasicParsing
Invoke-WebRequest 'http://localhost:5105/health/ready' -UseBasicParsing
Invoke-WebRequest 'http://localhost:5110/health/live' -UseBasicParsing
Invoke-WebRequest 'http://localhost:5110/health/ready' -UseBasicParsing
Invoke-WebRequest 'http://localhost:5121/.well-known/jwks.json' -UseBasicParsing
```

Resultado saudável: HTTP 200 e corpo JSON `{"estado":"Saudavel"}` nos health endpoints. O endpoint JWKS deve responder HTTP 200, `Cache-Control: public, max-age=60` e JSON com `keys`; cada chave utilizável tem `kty=RSA`, `use=sig`, `alg=RS256`, `kid`, `n`, `e`. Readiness pode retornar 503 se banco/schema/migrations não estiverem prontos. Liveness apenas confirma processo.

## 9. Contratos HTTP reais e testes manuais

### 9.1. Rotas publicadas pelo Gateway

| Método e caminho | Serviço de destino | Resultado funcional |
|---|---|---|
| `POST /api/v1/cadastros` | Identidade | 201 se Ativo; 202 se Pendente ou RevisaoNecessaria; 400/409/503 por validação/conflito/falha transitória; limitador pode responder 429 |
| `GET /api/v1/cadastros/{guid}/status` | Identidade | 200 status com `X-Segredo-Consulta` correto; 404 se não autorizado/não localizado; limitador pode responder 429 |
| `POST /api/v1/autenticacao` | Identidade | 200 tokens, 400 solicitação inválida, 401 credenciais inválidas; limitador pode responder 429 |
| `POST /api/v1/autenticacao/renovar` | Identidade | 200 tokens rotacionados; 401 token inválido/revogado/expirado; limitador pode responder 429 |
| `POST /api/v1/autenticacao/revogar` | Identidade | 204 sem corpo; limitador pode responder 429 |

O Gateway não oferece `/api/v1/usuarios` nem `/.well-known/jwks.json`. As rotas acima não implicam autorização JWT no Gateway; cada API conserva sua segurança. `Idempotency-Key` e `X-Segredo-Consulta` são headers dos contratos da Identidade.

### 9.2. Cadastrar e verificar status

Use valores fictícios descartáveis. Gere nova chave idempotente por operação:

```powershell
$gateway = 'http://localhost:5110'
$chaveCadastro = [guid]::NewGuid().ToString('D')
$corpoCadastro = @{ IdentificadorAcesso = 'estudo-usuario-2026-001'; Senha = 'Exemplo-Local-9!nao-reutilizar' } | ConvertTo-Json
$respostaCadastro = Invoke-WebRequest -Method Post -Uri "$gateway/api/v1/cadastros" -Headers @{ 'Idempotency-Key' = $chaveCadastro } -ContentType 'application/json' -Body $corpoCadastro -UseBasicParsing
$cadastro = $respostaCadastro.Content | ConvertFrom-Json
$respostaCadastro.StatusCode
$cadastro
```

Esperado: HTTP **201** e `situacao` `Ativo` quando Usuarios criou/confirmou perfil durante as tentativas síncronas. Se integração estiver temporariamente indisponível, HTTP **202** com `Pendente`; falha permanente externa também é aceita com estado `RevisaoNecessaria`. A resposta contém `identificadorIdentidade`, `situacao` e `segredoConsulta`. `Location` interno é removido pelo Gateway. O formato JSON do status segue configuração ASP.NET Core (nomes camelCase); os valores enum de identidade são `Pendente`, `Ativo` e `RevisaoNecessaria`.

Consulte o status com o segredo recém-retornado:

```powershell
$id = $cadastro.identificadorIdentidade
$segredoConsulta = $cadastro.segredoConsulta
Invoke-RestMethod -Method Get -Uri "$gateway/api/v1/cadastros/$id/status" -Headers @{ 'X-Segredo-Consulta' = $segredoConsulta }
```

Esperado: HTTP 200 com `identificadorIdentidade` e `situacao`. O segredo de consulta não é uma senha de login nem uma chave de idempotência.

### 9.3. Autenticar, renovar e revogar

Execute depois de confirmar estado `Ativo`:

```powershell
$credenciais = @{ IdentificadorAcesso = 'estudo-usuario-2026-001'; Senha = 'Exemplo-Local-9!nao-reutilizar' } | ConvertTo-Json
$tokens = Invoke-RestMethod -Method Post -Uri "$gateway/api/v1/autenticacao" -ContentType 'application/json' -Body $credenciais
$tokens
```

Esperado: HTTP **200**, `tokenAcesso`, `expiraTokenAcessoEm`, `tokenRenovacao` e `expiraTokenRenovacaoEm`. Access JWT usa RS256, issuer/audience configuráveis (padrões `Identidade`/`AplicacaoCadastro`), validade padrão 900 segundos; refresh opaco tem validade padrão 7 dias e é armazenado como hash.

Rotacione o token de renovação e guarde o par novo retornado:

```powershell
$renovacao = @{ TokenRenovacao = $tokens.tokenRenovacao } | ConvertTo-Json
$tokensNovos = Invoke-RestMethod -Method Post -Uri "$gateway/api/v1/autenticacao/renovar" -ContentType 'application/json' -Body $renovacao
$tokensNovos
```

Esperado: HTTP **200** e novo access/refresh token. Revogue a família com o token atual recém-emitido:

```powershell
$revogacao = @{ TokenRenovacao = $tokensNovos.tokenRenovacao } | ConvertTo-Json
Invoke-WebRequest -Method Post -Uri "$gateway/api/v1/autenticacao/revogar" -ContentType 'application/json' -Body $revogacao -UseBasicParsing
```

Esperado: HTTP **204 No Content**. Uma tentativa subsequente de usar token revogado deve falhar (401 no fluxo de renovação). A autenticação e operações de token estão sujeitas aos limites distribuídos no MySQL; exceder limite pode responder 429 ou indisponibilidade do banco pode resultar em 503.

### 9.4. Provar perfil e Outbox no banco

Usuarios não implementa endpoint HTTP de consulta de perfil; a API tem somente `POST /api/v1/usuarios`, protegido por JWT de serviço. Verifique no banco do proprietário (exemplo dentro do container, com prompt de senha):

```powershell
docker exec -it mysql-usuarios mysql -u cadastro_usuarios -p usuarios -e "SELECT IdentidadeId FROM PerfisUsuarios WHERE IdentidadeId = '$id';"
docker exec -it mysql-identidade mysql -u cadastro_identidade -p identidade -e "SELECT i.Identificador, i.Situacao, e.Situacao AS SituacaoOutbox, e.QuantidadeTentativas, e.ProximaTentativaEmUtc FROM Identidades i JOIN EventosCaixaSaida e ON e.IdentificadorIdentidade = i.Identificador WHERE i.Identificador = '$id';"
```

Algumas versões de `mysql` não pedem senha em prompt junto de `-e`; nesse caso abra sessão interativa (`docker exec -it mysql-usuarios mysql -u cadastro_usuarios -p usuarios`) e execute somente a consulta SQL. Esperado após sucesso: uma linha em `PerfisUsuarios`, identidade `Ativo` e evento da Outbox concluído; enquanto serviço indisponível/transitório, a identidade permanece `Pendente` e o evento é reprogramado. Use consultas read-only; a resposta da API de Usuarios para criação é 201 sem corpo (repetição idempotente 200 sem corpo).

Contrato interno documentado: `POST http://localhost:5105/api/v1/usuarios`, `Authorization: Bearer <JWT serviço>`, `Idempotency-Key: <GUID D estável da Outbox>`, JSON exato `{"IdentidadeId":"<GUID>"}`. Sucesso inicial 201; repetição equivalente 200; erros 400/401/403/409/503 conforme validação, credencial, autorização, conflito ou dependência temporariamente indisponível. Não invoque esse endpoint sem token válido emitido pela Identidade.

## 10. Docker Compose

Cada serviço tem seu próprio Compose; não existe Compose geral da plataforma e nenhum deve ser criado como parte deste guia.

| Diretório/arquivo | Inicia | Portas host padrão | Notas |
|---|---|---|---|
| `Gateway/docker-compose.yml` | Só Gateway | `127.0.0.1:8080` | Destino padrão `host.docker.internal:5121`; não inicia APIs de negócio |
| `Identidade/docker-compose.yml` | MySQL 8.4 + API Identidade | MySQL `127.0.0.1:13306`, API 8080 | Production no container; requer credenciais, HMAC, PFX e dois PEM privados; rede própria |
| `Usuarios/docker-compose.yml` | MySQL 8.4 + API Usuarios | MySQL `127.0.0.1:13307`, API 8081 | Development no container; exige JWKS/issuer/audience/cliente e connection string; volume próprio |

Compose carrega `.env` local no diretório do projeto. Não coloque `.env` versionado. Validar configuração sem subir serviços e operar um Compose individual:

Gateway e Identidade usam ambos a porta host `8080` por padrão. Se for necessário manter os dois containers ao mesmo tempo, escolha outra porta host para um deles, por exemplo `GATEWAY_PORTA_HOST=8082`; isso não conecta as redes entre Compose.

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Gateway'
docker compose config --quiet
docker compose up --build -d
docker compose logs -f gateway
docker compose down

Set-Location 'C:\Dev\AplicacaoCadastro\Identidade'
docker compose config --quiet
docker compose up --build -d
docker compose logs -f api-identidade
docker compose down

Set-Location 'C:\Dev\AplicacaoCadastro\Usuarios'
docker compose config --quiet
docker compose up --build -d
docker compose logs -f api-usuarios
docker compose down
```

Usuários podem usar `docker compose ps` e `docker compose logs -f mysql-identidade`/`mysql-usuarios` para diagnóstico. `docker compose down` mantém os volumes; não acrescente `-v` salvo quando a intenção consciente for apagar **os dados locais daquele projeto**. Cada compose tem uma rede isolada. Os endereços DNS `mysql-*` servem somente aos containers do mesmo Compose.

Para os containers/volumes de banco criados na seção 4.2, os nomes são específicos e conhecidos. **Os comandos seguintes apagam containers e, na segunda linha, permanentemente os dados MySQL locais nesses dois volumes; execute apenas se realmente quiser descartá-los:**

```powershell
docker rm -f mysql-identidade mysql-usuarios
docker volume rm dados-mysql-identidade dados-mysql-usuarios
```

**Limite do modo integrado em containers:** os Compose são independentes e nenhum anexa o outro à mesma rede. Além disso, Usuarios rejeita JWKS HTTP salvo Development com opt-in e destino loopback; `host.docker.internal` não é loopback dentro do container. O fluxo que permite testar a plataforma completa sem alterar configuração é executar as três APIs no host (seção 7), com somente os bancos em containers. Não afirme que os três Compose formam por si só uma plataforma comunicante.

## 11. Kubernetes e Istio

O runbook abaixo é a sequência única para o laboratório `kind`. Os manifestos podem ser renderizados sem cluster. **Nenhum manifesto foi aplicado por este guia.** O `Deployment` das APIs só deve ser aplicado depois que os bancos tiverem sido restaurados e suas migrations controladas concluídas; por isso a implantação é intencionalmente dividida em fases, em vez de iniciar Pods antes do schema.

### 11.1. Arquitetura e Kustomize

Cada serviço permanece independente e tem namespace próprio: `gateway`, `identidade` e `usuarios`. Gateway não possui banco. Identidade e Usuarios têm StatefulSet MySQL, Service e PVC independentes em seus namespaces. O PVC `local-path` é apropriado ao laboratório kind; os dados ficam nos nós Docker do kind e não sobrevivem à remoção do cluster, portanto mantenha backup externo. O MySQL local atual e seus volumes não são alterados.

Os três Services de APIs atendem **somente HTTPS** na porta 443 → container 8443. A Identidade chama Usuarios em `https://usuarios-api.usuarios.svc.cluster.local/`; Usuarios busca JWKS em `https://identidade-api.identidade.svc.cluster.local/.well-known/jwks.json`; YARP chama Identidade em `https://identidade-api.identidade.svc.cluster.local/`. Certificados de servidor têm SAN para esses FQDNs e a CA do laboratório é montada como confiável em cada consumidor (`SSL_CERT_FILE`). Validação TLS permanece habilitada. `AllowedHosts` e Host das probes usam os DNS dos Services; se houver host público/Ingress, inclua-o por overlay e mantenha a lista específica.

Imagens de API seguem `cadastro-seguro/<serviço>:local`, são carregadas no kind e usam `imagePullPolicy: Never`; não há publicação em registry. Dockerfiles existentes continuam em .NET 10. Há Kustomize por serviço, composição completa na raiz e overlay de laboratório:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro'
kubectl kustomize 'Gateway\manifestos\kubernetes'
kubectl kustomize 'Identidade\manifestos\kubernetes'
kubectl kustomize 'Usuarios\manifestos\kubernetes'
kubectl kustomize '.'
kubectl kustomize 'overlays\kind'
```

Os overlays herdam os manifestos-base e podem usar `patches` para hostnames, réplicas/recursos e armazenamento do ambiente sem duplicar manifests. Ao alterar DNS, atualize juntos `AllowedHosts`, SAN, URLs e probes; não copie o conteúdo dos manifestos-base.

### 11.2. Sequência operacional do laboratório

#### 1. Pré-requisitos

Instale Docker Desktop com suporte a kind, `kind`, `kubectl`, OpenSSL, .NET SDK 10, `dotnet-ef` 10.0.12 e um cliente `docker`. Para criar o PVC, o cluster precisa de StorageClass `local-path` provisionada por um provisioner compatível com kind. Revise e instale o provisioner aprovado para o ambiente; os manifestos não instalam componentes de infraestrutura de terceiros.

#### 2. Verificar kind e kubectl

```powershell
$cluster = 'cadastro-lab'
kind get clusters
kubectl config use-context "kind-$cluster"

if ((kubectl config current-context) -ne "kind-$cluster") {
    throw 'Contexto Kubernetes incorreto. Operação cancelada.'
}

kubectl cluster-info
kubectl get nodes -o wide
kubectl get storageclass
```

Se o cluster ainda não existir, crie-o uma vez com `kind create cluster --name $cluster`. A seleção e a validação acima devem ser repetidas imediatamente antes de cada bloco `kubectl apply`; operações são interrompidas caso o contexto não seja `kind-cadastro-lab`.

#### 3. Preparar os bancos sem tocar nos volumes atuais

Os Compose locais mantêm MySQL 8.4 separados e publicados apenas em loopback; Pods não usam `localhost` do Windows. Os manifestos criam bancos separados `identidade` e `usuarios` no cluster, cada um com seu PVC. Gere backup lógico externo de cada banco numa janela consistente, sem apagar nem modificar os containers/volumes de origem. Restringa acesso aos dumps, pois podem conter dados pessoais. Exemplo para Identidade (repita em `Usuarios` com `mysql-usuarios` e `usuarios`):

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Identidade'
$origem = (docker compose ps -q mysql-identidade).Trim()
if (-not $origem) { throw 'Container MySQL de Identidade não está em execução.' }
$dumpIdentidade = Join-Path $env:LOCALAPPDATA 'AplicacaoCadastro\backups\identidade.sql'
New-Item -ItemType Directory -Force (Split-Path $dumpIdentidade) | Out-Null
$comandoDump = 'docker exec {0} sh -c "MYSQL_PWD=$MYSQL_PASSWORD mysqldump --user=$MYSQL_USER --no-create-db --single-transaction --routines --triggers --databases identidade" > "{1}"' -f $origem, $dumpIdentidade
& $env:ComSpec /d /c $comandoDump
if ($LASTEXITCODE -ne 0) { throw 'Exportação do MySQL de Identidade falhou.' }
```

O redirecionamento feito por `cmd.exe` mantém o fluxo nativo do dump sem conversão de encoding do PowerShell. Repita com `mysql-usuarios`/`usuarios`, gravando em `usuarios.sql`; valide ambos por ferramenta aprovada. Não prossiga sem cópia consistente e validada. O backup não é versionado.

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Usuarios'
$origem = (docker compose ps -q mysql-usuarios).Trim()
if (-not $origem) { throw 'Container MySQL de Usuarios não está em execução.' }
$dumpUsuarios = Join-Path $env:LOCALAPPDATA 'AplicacaoCadastro\backups\usuarios.sql'
$comandoDump = 'docker exec {0} sh -c "MYSQL_PWD=$MYSQL_PASSWORD mysqldump --user=$MYSQL_USER --no-create-db --single-transaction --routines --triggers --databases usuarios" > "{1}"' -f $origem, $dumpUsuarios
& $env:ComSpec /d /c $comandoDump
if ($LASTEXITCODE -ne 0) { throw 'Exportação do MySQL de Usuarios falhou.' }
```

#### 4. Preparar certificados e CA

Crie uma CA privada de laboratório e três certificados servidor distintos; não reutilize nem substitua certificados de Data Protection/JWT existentes. Mantenha chave privada da CA, chaves dos servidores e PFX fora do repositório, com ACL restrita. A CA pública (`lab-ca.crt`) será distribuída aos três namespaces; não distribua `lab-ca.key`.

```powershell
$segredos = Join-Path $env:LOCALAPPDATA 'AplicacaoCadastro\kubernetes-segredos'
New-Item -ItemType Directory -Force $segredos | Out-Null
openssl req -x509 -newkey rsa:4096 -sha256 -days 3650 `
  -keyout "$segredos\lab-ca.key" -out "$segredos\lab-ca.crt" `
  -subj '/CN=AplicacaoCadastro laboratorio CA'
```

Para cada DNS abaixo, crie uma chave e CSR RSA, assine com essa CA e exporte a chave/certificado para PFX. A extensão do certificado precisa conter `basicConstraints=CA:FALSE`, `keyUsage=digitalSignature,keyEncipherment`, `extendedKeyUsage=serverAuth` e `subjectAltName=DNS:<FQDN>`. FQDNs obrigatórios:

| Secret TLS | SAN DNS |
|---|---|
| `gateway-api-tls` | `gateway-api.gateway.svc.cluster.local` |
| `identidade-api-tls` | `identidade-api.identidade.svc.cluster.local` |
| `usuarios-api-tls` | `usuarios-api.usuarios.svc.cluster.local` |

Exemplo de assinatura/exportação (repita para os três certificados substituindo o nome/DNS; OpenSSL solicita senha do PFX interativamente):

```powershell
$dns = 'gateway-api.gateway.svc.cluster.local'
$nome = 'gateway-api'
@"
basicConstraints=CA:FALSE
keyUsage=digitalSignature,keyEncipherment
extendedKeyUsage=serverAuth
subjectAltName=DNS:$dns
"@ | Set-Content -Encoding ascii "$segredos\$nome.ext"
openssl req -new -newkey rsa:2048 -nodes -keyout "$segredos\$nome.key" `
  -out "$segredos\$nome.csr" -subj "/CN=$dns"
openssl x509 -req -in "$segredos\$nome.csr" -CA "$segredos\lab-ca.crt" `
  -CAkey "$segredos\lab-ca.key" -CAcreateserial -out "$segredos\$nome.crt" `
  -days 365 -sha256 -extfile "$segredos\$nome.ext"
openssl pkcs12 -export -out "$segredos\$nome.pfx" -inkey "$segredos\$nome.key" `
  -in "$segredos\$nome.crt" -certfile "$segredos\lab-ca.crt"
```

Armazene cada senha PFX nos arquivos externos correspondentes a seguir através do gerenciador seguro. Não imprima nem cole segredos no terminal/documentação. Use certificados ainda vigentes e renove-os antes da expiração. Execute os passos seguintes no mesmo shell PowerShell ou redefina `$segredos` para esse diretório.

#### 5. Criar Secrets a partir de arquivos externos

Crie os namespaces antes dos Secrets. Os arquivos de valores simples devem conter apenas o valor, sem quebra de linha final; os PEM/PFX são os arquivos binários/textuais já existentes, sem conversão. Ajuste `$segredos` e os nomes dos arquivos aos materiais externos existentes; não regenere nem copie os PEM já usados pela Identidade.

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro'
$cluster = 'cadastro-lab'
kind get clusters
kubectl config use-context "kind-$cluster"

if ((kubectl config current-context) -ne "kind-$cluster") {
    throw 'Contexto Kubernetes incorreto. Operação cancelada.'
}

kubectl apply -f 'Gateway\manifestos\kubernetes\namespace.yaml'
kubectl apply -f 'Identidade\manifestos\kubernetes\namespace.yaml'
kubectl apply -f 'Usuarios\manifestos\kubernetes\namespace.yaml'

function Set-SecretFromFiles([string]$Name, [string]$Namespace, [string[]]$Mappings) {
  $yaml = kubectl create secret generic $Name -n $Namespace @Mappings --dry-run=client -o yaml
  if ($LASTEXITCODE -ne 0) { throw "Falha ao preparar Secret $Name em $Namespace." }
  $yaml | kubectl apply -f -
  if ($LASTEXITCODE -ne 0) { throw "Falha ao aplicar Secret $Name em $Namespace." }
}

Set-SecretFromFiles 'laboratorio-ca' 'gateway' @("--from-file=ca.crt=$segredos\lab-ca.crt")
Set-SecretFromFiles 'laboratorio-ca' 'identidade' @("--from-file=ca.crt=$segredos\lab-ca.crt")
Set-SecretFromFiles 'laboratorio-ca' 'usuarios' @("--from-file=ca.crt=$segredos\lab-ca.crt")
Set-SecretFromFiles 'gateway-api-tls' 'gateway' @("--from-file=certificado.pfx=$segredos\gateway-api.pfx")
Set-SecretFromFiles 'gateway-api-secrets' 'gateway' @("--from-file=CertificadoTlsSenha=$segredos\gateway-api-tls-senha.txt")
Set-SecretFromFiles 'identidade-api-tls' 'identidade' @("--from-file=certificado.pfx=$segredos\identidade-api.pfx")
Set-SecretFromFiles 'identidade-mysql' 'identidade' @(
  "--from-file=username=$segredos\identidade-mysql-username.txt",
  "--from-file=password=$segredos\identidade-mysql-password.txt",
  "--from-file=root-password=$segredos\identidade-mysql-root-password.txt")
Set-SecretFromFiles 'identidade-conexao-mysql' 'identidade' @("--from-file=cadeia-conexao=$segredos\identidade-connection-string.txt")
Set-SecretFromFiles 'identidade-segredos' 'identidade' @(
  "--from-file=chave-impressao-digital=$segredos\identidade-hmac-v1.txt",
  "--from-file=senha-certificado-protecao=$segredos\certificado-protecao-senha.txt",
  "--from-file=usuarios-emissor=$segredos\usuarios-emissor.txt",
  "--from-file=usuarios-audiencia=$segredos\usuarios-audiencia.txt",
  "--from-file=usuarios-cliente-id=$segredos\usuarios-cliente-id.txt",
  "--from-file=usuarios-chave-privada-kid=$segredos\usuarios-chave-kid.txt",
  "--from-file=token-acesso-chave-privada-kid=$segredos\token-acesso-kid.txt",
  "--from-file=identidade-api-tls-senha=$segredos\identidade-api-tls-senha.txt")
$segredosIdentidade = Join-Path $env:LOCALAPPDATA 'AplicacaoCadastro\Identidade\segredos'
Set-SecretFromFiles 'identidade-material-criptografico' 'identidade' @(
  "--from-file=certificado-protecao.pfx=$segredosIdentidade\protecao.pfx",
  "--from-file=chave-servico-usuarios.pem=$segredosIdentidade\servico-usuarios-privada.pem",
  "--from-file=chave-token-acesso.pem=$segredosIdentidade\token-acesso-privada.pem")
Set-SecretFromFiles 'usuarios-mysql' 'usuarios' @(
  "--from-file=username=$segredos\usuarios-mysql-username.txt",
  "--from-file=password=$segredos\usuarios-mysql-password.txt",
  "--from-file=root-password=$segredos\usuarios-mysql-root-password.txt")
Set-SecretFromFiles 'usuarios-api-tls' 'usuarios' @("--from-file=certificado.pfx=$segredos\usuarios-api.pfx")
Set-SecretFromFiles 'usuarios-api-secrets' 'usuarios' @(
  "--from-file=ConnectionStrings__Usuarios=$segredos\usuarios-connection-string.txt",
  "--from-file=AutenticacaoServico__Emissor=$segredos\usuarios-emissor.txt",
  "--from-file=AutenticacaoServico__Audiencia=$segredos\usuarios-audiencia.txt",
  "--from-file=AutenticacaoServico__ClienteId=$segredos\usuarios-cliente-id.txt",
  "--from-file=AutenticacaoServico__EnderecoJwks=$segredos\usuarios-jwks-url.txt",
  "--from-file=CertificadoTlsSenha=$segredos\usuarios-api-tls-senha.txt")
```

`identidade-chaves-hmac` é opcional e só se aplica durante rotação coordenada de chave. Para uma instalação inicial sem v2, omita essa chamada (o Deployment marca a referência como opcional). Não inclua esse Secret para substituir/remover a chave v1 existente.

Somente durante uma rotação já planejada, crie-o com a nova chave previamente distribuída e preserve também a v1:

```powershell
$cluster = 'cadastro-lab'
kind get clusters
kubectl config use-context "kind-$cluster"

if ((kubectl config current-context) -ne "kind-$cluster") {
    throw 'Contexto Kubernetes incorreto. Operação cancelada.'
}

Set-SecretFromFiles 'identidade-chaves-hmac' 'identidade' @("--from-file=Seguranca__ImpressaoDigital__ChavesBase64__v2=$segredos\identidade-hmac-v2.txt")
```

| Secret | Chaves/formato e uso |
|---|---|
| `gateway-api-tls` (`gateway`) | `certificado.pfx`: PFX servidor com chave privada e cadeia; senha fora do arquivo. Montado em `/run/tls/certificado.pfx`. |
| `gateway-api-secrets` (`gateway`) | `CertificadoTlsSenha`: senha do PFX → `Kestrel__Endpoints__Https__Certificate__Password`. |
| `laboratorio-ca` (em cada namespace) | `ca.crt`: certificado público PEM da CA; montado em `/run/ca/ca.crt`, referenciado por `SSL_CERT_FILE`. Não contém a chave privada da CA. |
| `identidade-conexao-mysql` (`identidade`) | `cadeia-conexao`: connection string MySQL textual para `ConnectionStrings__Identidade`, apontando a `mysql.identidade.svc.cluster.local:3306`, database `identidade`. |
| `identidade-segredos` (`identidade`) | `chave-impressao-digital`: HMAC Base64 com pelo menos 32 bytes; `senha-certificado-protecao`: senha do PFX de Data Protection; `usuarios-emissor`, `usuarios-audiencia`, `usuarios-cliente-id`: valores de validação do JWT de serviço; `usuarios-chave-privada-kid`, `token-acesso-chave-privada-kid`: `kid` existentes; `identidade-api-tls-senha`: senha do certificado TLS do Service. |
| `identidade-material-criptografico` (`identidade`) | `certificado-protecao.pfx`, `chave-servico-usuarios.pem`, `chave-token-acesso.pem`: PFX de Data Protection e PEM RSA privados existentes, montados somente leitura em `/run/segredos`. |
| `identidade-chaves-hmac` (`identidade`, opcional) | Variáveis completas `Seguranca__ImpressaoDigital__ChavesBase64__<versão>` durante rotação; manter v1 e fazer rollout coordenado. |
| `identidade-api-tls` (`identidade`) | `certificado.pfx`: TLS do endpoint HTTPS, distinto do PFX de Data Protection; montado em `/run/tls`. |
| `identidade-mysql` (`identidade`) / `usuarios-mysql` (`usuarios`) | `username`, `password`, `root-password`: credenciais exclusivas de cada MySQL StatefulSet; env do container MySQL. Não compartilhe usuários/senhas entre bancos. |
| `usuarios-api-secrets` (`usuarios`) | `ConnectionStrings__Usuarios`: connection string para `mysql.usuarios.svc.cluster.local:3306`, database `usuarios`; `AutenticacaoServico__Emissor`, `__Audiencia`, `__ClienteId`: devem corresponder ao JWT da Identidade; `AutenticacaoServico__EnderecoJwks`: URL HTTPS completa `https://identidade-api.identidade.svc.cluster.local/.well-known/jwks.json`; `CertificadoTlsSenha`: senha TLS. |
| `usuarios-api-tls` (`usuarios`) | `certificado.pfx`: PFX servidor com SAN DNS `usuarios-api.usuarios.svc.cluster.local`, montado em `/run/secrets/usuarios-api-cert.pfx`. |

Os Pods montam somente os arquivos estritamente necessários. Secrets de MySQL precisam usar as mesmas credenciais da connection string do app correspondente. Verifique apenas nomes/chaves e metadados (`kubectl describe secret`); não use `kubectl get secret -o yaml` nem imprima os valores.

Os Secrets do Kubernetes são base64, não criptografia; proteja o cluster/etcd e use um secret manager ou encryption-at-rest em ambientes além deste laboratório.

#### 6. Construir as imagens locais

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Gateway'
docker build -t cadastro-seguro/gateway:local -f Dockerfile .
Set-Location 'C:\Dev\AplicacaoCadastro\Identidade'
docker build -t cadastro-seguro/identidade:local -f Dockerfile .
Set-Location 'C:\Dev\AplicacaoCadastro\Usuarios'
docker build -t cadastro-seguro/usuarios:local -f Dockerfile .
```

Os Dockerfiles mantêm a versão .NET 10 existente. As tags `:local` servem apenas ao kind e não são publicadas.

#### 7. Carregar e conferir imagens no kind

```powershell
$cluster = 'cadastro-lab'
kind load docker-image cadastro-seguro/gateway:local --name $cluster
kind load docker-image cadastro-seguro/identidade:local --name $cluster
kind load docker-image cadastro-seguro/usuarios:local --name $cluster
foreach ($node in (kind get nodes --name $cluster)) {
  docker exec $node crictl images | Select-String 'cadastro-seguro/(gateway|identidade|usuarios)'
}
```

Após reconstruir uma imagem com a mesma tag, carregue-a novamente e reinicie somente o Deployment correspondente. Para mudar a tag, ajuste a imagem no overlay e carregue exatamente essa tag no kind.

#### 8. Aplicar namespaces e bancos

Secrets e a StorageClass `local-path` devem existir antes dos StatefulSets. Aplique a infraestrutura de dados sem iniciar as APIs:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro'
$cluster = 'cadastro-lab'
kind get clusters
kubectl config use-context "kind-$cluster"

if ((kubectl config current-context) -ne "kind-$cluster") {
    throw 'Contexto Kubernetes incorreto. Operação cancelada.'
}

kubectl apply -f 'Gateway\manifestos\kubernetes\namespace.yaml'
kubectl apply -f 'Identidade\manifestos\kubernetes\namespace.yaml'
kubectl apply -f 'Usuarios\manifestos\kubernetes\namespace.yaml'
kubectl apply -n identidade -f 'Identidade\manifestos\kubernetes\mysql.yaml'
kubectl apply -n usuarios -f 'Usuarios\manifestos\kubernetes\mysql.yaml'
kubectl rollout status -n identidade statefulset/mysql
kubectl rollout status -n usuarios statefulset/mysql
kubectl get pvc -n identidade
kubectl get pvc -n usuarios
```

Os StatefulSets usam MySQL 8.4, um PVC de 5 GiB e um Secret distinto por banco. Não altere nem remova os volumes dos Compose locais.

#### 9. Aplicar ConfigMaps e Services; aguardar Deployments

É seguro preparar os ConfigMaps/Services antes das migrations. **Não aplique ainda os três Deployments**. Para aplicar somente ConfigMaps e Services:

```powershell
$cluster = 'cadastro-lab'
kind get clusters
kubectl config use-context "kind-$cluster"

if ((kubectl config current-context) -ne "kind-$cluster") {
    throw 'Contexto Kubernetes incorreto. Operação cancelada.'
}

kubectl apply -n gateway -f 'Gateway\manifestos\kubernetes\configmap.yaml'
kubectl apply -n gateway -f 'Gateway\manifestos\kubernetes\service.yaml'
kubectl apply -n identidade -f 'Identidade\manifestos\kubernetes\configmap.yaml'
kubectl apply -n identidade -f 'Identidade\manifestos\kubernetes\service.yaml'
kubectl apply -n usuarios -f 'Usuarios\manifestos\kubernetes\configmap.yaml'
kubectl apply -n usuarios -f 'Usuarios\manifestos\kubernetes\service.yaml'
```

As referências a namespaces e os ConfigMaps/Services ficam prontos sem iniciar containers de API. Aplique os Deployments apenas após o passo 10.

#### 10. Restaurar dados e executar migrations controladas

Para migração de dados, exporte os dois bancos separadamente dos containers locais (passo 3), copie cada dump para o Pod MySQL correspondente e importe somente no database de mesmo nome usando o usuário desse banco (`MYSQL_USER`/`MYSQL_PASSWORD`). Faça isso somente em PVCs recém-criados e vazios: um dump SQL pode conter `DROP TABLE` e reimportá-lo num banco já utilizado substitui os dados do destino.

```powershell
$cluster = 'cadastro-lab'
kind get clusters
kubectl config use-context "kind-$cluster"

if ((kubectl config current-context) -ne "kind-$cluster") {
    throw 'Contexto Kubernetes incorreto. Operação cancelada.'
}

$dumpIdentidade = Join-Path $env:LOCALAPPDATA 'AplicacaoCadastro\backups\identidade.sql'
$podIdentidade = (kubectl get pod -n identidade -l app.kubernetes.io/name=mysql -o jsonpath='{.items[0].metadata.name}').Trim()
kubectl cp $dumpIdentidade "identidade/${podIdentidade}:/tmp/identidade.sql"
kubectl exec -n identidade $podIdentidade -- sh -c 'MYSQL_PWD="$MYSQL_PASSWORD" mysql --user="$MYSQL_USER" --database=identidade --default-character-set=utf8mb4 < /tmp/identidade.sql'

$dumpUsuarios = Join-Path $env:LOCALAPPDATA 'AplicacaoCadastro\backups\usuarios.sql'
$podUsuarios = (kubectl get pod -n usuarios -l app.kubernetes.io/name=mysql -o jsonpath='{.items[0].metadata.name}').Trim()
kubectl cp $dumpUsuarios "usuarios/${podUsuarios}:/tmp/usuarios.sql"
kubectl exec -n usuarios $podUsuarios -- sh -c 'MYSQL_PWD="$MYSQL_PASSWORD" mysql --user="$MYSQL_USER" --database=usuarios --default-character-set=utf8mb4 < /tmp/usuarios.sql'
```

Não remova nem reutilize os volumes de origem. Restrinja os dumps, interrompa/gracie escritas durante o snapshot e valide a contagem/consistência com consultas read-only antes do corte. Faça backup do PVC do laboratório antes de uma migração de schema.

Com o Service MySQL disponível, abra um port-forward em terminal próprio por database; exemplo para Identidade:

```powershell
$cluster = 'cadastro-lab'
kind get clusters
kubectl config use-context "kind-$cluster"

if ((kubectl config current-context) -ne "kind-$cluster") {
    throw 'Contexto Kubernetes incorreto. Operação cancelada.'
}

kubectl port-forward --address 127.0.0.1 -n identidade service/mysql 13316:3306
```

Em outro terminal, carregue a connection string do arquivo externo correspondente (não a imprima), e execute a migration explicitamente. Para Usuarios use porta local `13317`, `ConnectionStrings__Usuarios`, solução/projeto e contexto de Usuarios:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Identidade'
$segredos = Join-Path $env:LOCALAPPDATA 'AplicacaoCadastro\kubernetes-segredos'
$env:ConnectionStrings__Identidade = Get-Content -Raw "$segredos\identidade-connection-string-local.txt"
try {
  dotnet ef database update --project 'codigo-fonte\Identidade.Infraestrutura\Identidade.Infraestrutura.csproj' --startup-project 'codigo-fonte\Identidade.Infraestrutura\Identidade.Infraestrutura.csproj'
  if ($LASTEXITCODE -ne 0) { throw 'Migration de Identidade falhou.' }
} finally { Remove-Item Env:\ConnectionStrings__Identidade -ErrorAction SilentlyContinue }
```

Para Usuarios, encaminhe `service/mysql` na porta local `13317` em outro terminal, copie o dump `usuarios.sql` ao Pod e importe-o em `usuarios` com o mesmo procedimento. Depois:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Usuarios'
$segredos = Join-Path $env:LOCALAPPDATA 'AplicacaoCadastro\kubernetes-segredos'
dotnet tool restore
$env:ConnectionStrings__Usuarios = Get-Content -Raw "$segredos\usuarios-connection-string-local.txt"
try {
  dotnet tool run dotnet-ef database update --project 'codigo-fonte\Usuarios.Infraestrutura\Usuarios.Infraestrutura.csproj' --startup-project 'codigo-fonte\Usuarios.Infraestrutura\Usuarios.Infraestrutura.csproj' --context ContextoUsuarios
  if ($LASTEXITCODE -ne 0) { throw 'Migration de Usuarios falhou.' }
} finally { Remove-Item Env:\ConnectionStrings__Usuarios -ErrorAction SilentlyContinue }
```

As connection strings locais são arquivos externos diferentes das strings de cluster dos Secrets; devem apontar a `127.0.0.1:13316` (Identidade) e `127.0.0.1:13317` (Usuarios), mantendo database/credencial próprios. Verifique exit code antes de limpar variável. As APIs não executam migrations no startup.

#### 11. Aplicar e atualizar Deployments

Depois que cada banco foi restaurado e migrado, aplique a composição Kustomize completa (inclui namespaces, ConfigMaps, Services, Deployments e MySQL) ou aplique o `deployment.yaml` por serviço:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro'
$cluster = 'cadastro-lab'
kind get clusters
kubectl config use-context "kind-$cluster"

if ((kubectl config current-context) -ne "kind-$cluster") {
    throw 'Contexto Kubernetes incorreto. Operação cancelada.'
}

kubectl apply -k 'overlays\kind'
kubectl rollout status -n usuarios deployment/usuarios-api
kubectl rollout status -n identidade deployment/identidade-api
kubectl rollout status -n gateway deployment/gateway-api
```

Para rebuild com mesma tag local: `kind load docker-image cadastro-seguro/identidade:local --name $cluster` e `kubectl rollout restart -n identidade deployment/identidade-api`; repita para o serviço alterado. `imagePullPolicy: Never` impede pulls externos e causa falha explícita se a imagem não foi carregada no kind.

#### 12. Verificar prontidão

```powershell
$cluster = 'cadastro-lab'
kind get clusters
kubectl config use-context "kind-$cluster"

if ((kubectl config current-context) -ne "kind-$cluster") {
    throw 'Contexto Kubernetes incorreto. Operação cancelada.'
}

kubectl get pods -n gateway
kubectl get pods -n identidade
kubectl get pods -n usuarios
kubectl get svc -n gateway
kubectl get svc -n identidade
kubectl get svc -n usuarios
kubectl logs -n identidade deployment/identidade-api
kubectl describe -n usuarios deployment/usuarios-api
```

Probes startup/liveness usam `/health/live`; readiness usa `/health/ready` e exige MySQL/schema pronto. As probes HTTPS usam o FQDN como Host; validação TLS de clientes não é desativada. JWKS indisponível não torna readiness falsa nem provoca reinício de Usuarios.

#### 13. Testar comunicação e fluxo funcional

Do Pod Gateway para Identidade, Identidade para Usuarios e Usuarios para JWKS, valide DNS, certificado/SAN, cadeia e HTTP usando a CA montada:

```powershell
$cluster = 'cadastro-lab'
kind get clusters
kubectl config use-context "kind-$cluster"

if ((kubectl config current-context) -ne "kind-$cluster") {
    throw 'Contexto Kubernetes incorreto. Operação cancelada.'
}

kubectl exec -n gateway deployment/gateway-api -- curl --fail --show-error --cacert /run/ca/ca.crt 'https://identidade-api.identidade.svc.cluster.local/health/live'
kubectl exec -n identidade deployment/identidade-api -- curl --fail --show-error --cacert /run/ca/ca.crt 'https://usuarios-api.usuarios.svc.cluster.local/health/live'
kubectl exec -n usuarios deployment/usuarios-api -- curl --fail --show-error --cacert /run/ca/ca.crt 'https://identidade-api.identidade.svc.cluster.local/.well-known/jwks.json'
```

Para acessar a plataforma localmente, mantenha este port-forward em terminal próprio:

```powershell
$cluster = 'cadastro-lab'
kind get clusters
kubectl config use-context "kind-$cluster"

if ((kubectl config current-context) -ne "kind-$cluster") {
    throw 'Contexto Kubernetes incorreto. Operação cancelada.'
}

kubectl port-forward --address 127.0.0.1 -n gateway service/gateway-api 8443:443
```

Em outro terminal, valide HTTPS sem desabilitar a confiança/correspondência do certificado e repita os cenários funcionais das seções 9.1–9.4 (cadastro, status, autenticação, renovação e revogação) pelo Gateway:

```powershell
$segredos = Join-Path $env:LOCALAPPDATA 'AplicacaoCadastro\kubernetes-segredos'
curl.exe --fail --show-error --cacert "$segredos\lab-ca.crt" `
  --resolve 'gateway-api.gateway.svc.cluster.local:8443:127.0.0.1' `
  'https://gateway-api.gateway.svc.cluster.local:8443/health/ready'
```

Use dados descartáveis, não registre tokens e confirme o evento Outbox/perfil por consultas read-only nos bancos proprietários. Nenhum desses testes foi executado nesta preparação.

#### 14. Integrar Istio posteriormente

Istio não é requisito para o primeiro deploy e não substitui TLS de aplicação/CA. Em etapa separada: (a) habilite injeção de sidecars nos namespaces somente após validar as policies; (b) crie Istio Gateway/VirtualService para exposição aprovada, com TLS externo e `AllowedHosts`/proxies confiáveis coerentes; (c) planeje DestinationRule e políticas mTLS sem duplicar/originar TLS sobre conexões HTTPS da aplicação e sem relaxar verificação de certificado; (d) instale/valide observabilidade somente se a plataforma já oferecer os componentes; (e) só teste tráfego entre versões quando existirem imagens/deployments reais identificados por versão. Não há `v1`/`v2` fictícios nem manifests Istio neste repositório.

## 12. Troubleshooting baseado no código

| Sintoma | Como identificar | Causa/correção segura |
|---|---|---|
| SDK incompatível ou `NETSDK` | `dotnet --info`, build da solução | Use SDK .NET 10; em `Gateway`, respeite `global.json` 10.0.400 e `latestFeature` |
| Porta já em uso | Erro bind do Kestrel/Docker; `Get-NetTCPConnection -LocalPort 5105,5121,5110,13306,13307` | Pare/mude somente o processo seu ou configure porta e destino coerentes |
| Database inexistente/recusa de conexão | `docker ps`, `docker logs mysql-*`, readiness 503 | Confira container, porta 13306/13307, `ConnectionStrings__...`, usuário e database; não confunda porta interna 3306 com host |
| Migration pendente/schema inválido | `/health/ready` 503; `__EFMigrationsHistory` | Execute `dotnet ef database update` com projeto Infraestrutura/contexto e connection string do serviço correto |
| `dotnet-ef` ausente/versão errada | `dotnet ef --version`/`dotnet tool restore` | Usuarios usa `dotnet tool restore` fixado 10.0.12; Identidade exige ferramenta 10.0.12 instalada |
| Connection string inválida | Exceção ou readiness 503 | Confira `Server`, `Port`, `Database`, `User`, `Password`; evite quotes extras em valor PowerShell |
| Identidade falha ao iniciar por config | Logs de inicialização citam certificado, Data Protection, HMAC ou AllowedHosts | Configure PFX vigente + senha, diretório persistente, HMAC Base64 de >=32 bytes; host não wildcard fora Development |
| PEM inválido/`kid` ausente | JWKS 503 ou falha ao assinar login/integração | Verifique PEM RSA privada, >=2048 bits, caminho acessível e `Kid` correspondente; JWKS exige Kid único |
| JWKS inacessível/sem chave | Usuarios retorna 503 e `Retry-After`; `GET /.well-known/jwks.json` | Valide URL, rede, HTTPS fora Development, cache máximo 60s, chaves `RS256`, `kid` e resposta `keys`; não desative validação |
| Usuarios responde 401/403 ao cadastro interno | Logs sanitizados; Identity/Users issuer/audience/client divergentes | Mesmo `iss`, `aud`, `sub` permitido e `kid`; token deve conter `scope=perfis:criar`, RS256, `iat`, `exp` <=300s e chave publicada |
| Cadastro fica Pendente / Outbox não avança | Status protegido, logs Identity, SQL read-only em `EventosCaixaSaida` | Confirme endereço direto `Usuarios__EnderecoBase`, health Users, database/migration, JWKS e credenciais; recuperação roda a cada 30s conforme backoff/lease |
| Cadastro RevisaoNecessaria | Status e falha permanente mapeada | Investigue contrato/status HTTP de Usuarios (400/409 ou outros permanentes); corrija configuração/contrato antes de novo cadastro |
| Gateway 502/504 | Logs Gateway, conexão destino e URL | Confirme Identidade em 5121, destino YARP absoluto com `/` final, HTTP/HTTPS coerente; timeout padrão 60s. Health do Gateway não prova destino acessível |
| Gateway health OK, rota falha | `/health/ready` apenas checa configuração local | Gateway health não chama Identidade; verifique destino em separado |
| Container não inicia/health unhealthy | `docker compose config --quiet`, `docker compose ps`, `docker compose logs` | Preencha variáveis exigidas, confira arquivos PEM/PFX montados, portas, imagens e healthcheck |
| HTTP local recusado para integração | Erro de validação de `Usuarios:EnderecoBase` ou JWKS | HTTP permitido somente em Development + opt-in explícito + loopback. Não use `host.docker.internal` como se fosse loopback |
| Pod não fica pronto | `kubectl describe pod`, logs, readiness 503 | Verifique secrets, imagePull, DB migrado, hosts nas probes, DNS/namespace, PFX e TLS. Liveness pode seguir saudável com DB ausente |
| Service entre namespaces não resolve | `kubectl get svc -A`, DNS FQDN | Use DNS `service.namespace.svc.cluster.local`; Service sem namespace no manifesto vai para namespace aplicado |
| `kubectl apply --dry-run` falha | Conferir current context e mensagem da API | Distinga validação offline/Kustomize da validação server-side; não aplique em contexto ativo não autorizado |
| Istio não roteia entre versões | `istioctl analyze`, `kubectl get virtualservice,destinationrule -A` | Nenhum recurso/label de versão existe neste workspace; prepare política e deployments versionados antes do teste |

## 13. Divergências e bloqueios verificados

1. O `appsettings.json` de Identidade contém um endereço MySQL sem credenciais em `localhost:3306`; o Compose publica MySQL em 13306. Para executar APIs no host com Compose/containers DB, sobrescreva a connection string para a porta host 13306.
2. O appsettings de Identidade não define `Usuarios:EnderecoBase`; as opções permitem ausência durante startup, mas cadastro/Outbox não consegue chamar Usuarios sem esse endereço. Compose também exige esse valor.
3. Os ConfigMaps Kubernetes agora declaram `Usuarios__EnderecoBase` como URL HTTPS do Service Usuarios e o JWKS como URL HTTPS do Service Identidade; os Secrets mantêm emissor/audiência/cliente coordenados.
4. Cada API tem listener e Service HTTPS em Kubernetes. A raiz CA de laboratório é montada explicitamente nos consumidores e a validação padrão do certificado permanece habilitada.
5. Compose individual não é um ambiente de integração da plataforma: redes não são compartilhadas e HTTP local de JWKS tem a restrição de loopback. A execução integrada documentada é APIs no host e bancos em containers.
6. Não há endpoint de leitura de perfil em Usuarios. A validação do cadastro deve usar status da Identidade e consulta read-only SQL no banco dono; não inventar uma rota.
7. Há namespaces e composição Kustomize para os três serviços e overlay kind. Ingress/recursos Istio e tráfego entre versões seguem fora do primeiro deploy; o projeto não fixa versões mínimas/recomendadas de kind, kubectl, Istio ou Docker Desktop.
8. Os documentos históricos de arquitetura/planos não substituem código atual: este guia considera rotas YARP fechadas, HTTP local conforme ambiente, HTTPS nos Services Kubernetes, JWKS real, Data Protection com certificado, duas migrations independentes e processamento Outbox presente no código. Nenhuma operação de cluster ou HTTP de negócio foi executada nesta tarefa.

## 14. Testes disponíveis

Todas as soluções e projetos apontam a `net10.0`. Para validar compilação/testes sem chamar operações de cadastro real:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Gateway'
dotnet test 'Gateway.sln' --configuration Release

Set-Location 'C:\Dev\AplicacaoCadastro\Identidade'
dotnet test 'Identidade.sln' --configuration Release

Set-Location 'C:\Dev\AplicacaoCadastro\Usuarios'
dotnet test 'Usuarios.sln' --configuration Release
```

Os projetos de teste de integração usam Testcontainers.MySql 4.17.0, portanto Docker Desktop/Engine ativo é necessário para esses testes. As suites incluem testes unitários/HTTP, persistência e autenticação. **Esses comandos não foram executados nesta tarefa.**

## 15. Checklist final

### Máquina e infraestrutura
- [ ] SDK .NET 10 disponível; em `Gateway`, SDK compatível com `global.json`.
- [ ] Docker Desktop, `docker compose` e OpenSSL verificados.
- [ ] MySQL 8.4 de Identidade e Usuarios disponíveis em bancos independentes; volumes Docker locais de origem preservados.
- [ ] Databases `identidade` e `usuarios` e usuários com acesso isolado criados.
- [ ] Migrations aplicadas a cada database proprietário.

### Segredos e serviços
- [ ] HMAC v1 >=256 bits, PFX persistente e senha armazenados fora do workspace.
- [ ] PEM RS256 de token de acesso e PEM de serviço >=2048 bits; kids definidos.
- [ ] Identidade iniciada; liveness/readiness e JWKS confirmados.
- [ ] Usuarios iniciado com issuer/audience/client coerentes; liveness/readiness confirmados.
- [ ] Comunicação Identidade → Usuarios direta e autorizada.
- [ ] Outbox concluindo eventos; status Ativo e perfil no banco Usuarios confirmados.
- [ ] Gateway iniciado e health/rotas encaminhadas confirmados.
- [ ] Cadastro, autenticação, renovação e revogação validados com dados descartáveis.

### Docker e etapa futura
- [ ] Compose individual conferido; redes e dependências compreendidas.
- [ ] TLS/SAN/CA, namespaces, Secrets, imagens kind e migrations preparados antes do startup dos Deployments.
- [ ] Istio preparado com versões/recursos de tráfego ainda a definir; nenhum roteamento versionado presumido.

## Resumo da inspeção e entrega

- **Configurações de processo inventariadas** (linhas únicas nas tabelas, padrões de índice/versão contados uma vez): Gateway **10**, Identidade **52**, Usuarios **22**. Somam-se variáveis de interpolação do Compose: Gateway **3**, Identidade **17**, Usuarios **14**.
- **Bancos:** MySQL 8.4 `identidade` e MySQL 8.4 `usuarios`, isolados; nenhum banco para Gateway.
- **Dependências externas necessárias:** duas instâncias MySQL lógicas (mesma instância física é possível com isolamento); nenhuma dependência RabbitMQ/Redis/S3 implementada para o fluxo documentado.
- **Materiais externos:** preserve HMAC, PFX de Data Protection e chaves RSA/JWT existentes; gere apenas CA e certificados TLS próprios do laboratório, separados dos materiais criptográficos de negócio. Usuarios recebe somente JWKS público.
- **Ordem:** MySQL → databases/migrations → segredos/configuração → Identidade → validar JWKS → Usuarios → validar integração/Outbox → Gateway → testes HTTP completos.
- **Decisões Kubernetes:** namespaces `gateway`, `identidade`, `usuarios`; HTTPS interno com CA confiável; dois MySQL/PVCs isolados; imagens locais kind `cadastro-seguro/<serviço>:local`.
- **Validação desta entrega:** renders Kustomize para cada serviço, composição e overlay kind concluíram; `git diff --check` passou considerando CRLF do workspace. Nenhum `kubectl apply`, build, banco, migration, container ou teste funcional foi executado.
- **Documentação atualizada:** este guia e os guias operacionais Kubernetes dos três serviços.
