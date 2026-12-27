# Execução em container — API de Usuários

## Configuração local

`docker-compose.yml` inicia somente MySQL 8.4 e API de Usuários. O banco lógico, volume e serviço são exclusivos de Usuários. A porta MySQL local é vinculada a `127.0.0.1`; a API é publicada na porta configurada.

O Compose local executa em `Development` e pode usar HTTP local. Fora desse ambiente, a integração JWKS exige HTTPS (HTTP é aceito somente com opt-in explícito e destino loopback em Development).

As variáveis abaixo devem ser fornecidas no ambiente local ou em `.env` local **não versionado**. Não use credenciais reais em exemplos, logs ou commits:

| Variável | Uso |
|---|---|
| `USUARIOS_MYSQL_USER` | Usuário do banco local |
| `USUARIOS_MYSQL_PASSWORD` | Senha do banco local |
| `USUARIOS_MYSQL_ROOT_PASSWORD` | Senha administrativa apenas do container de desenvolvimento |
| `USUARIOS_ALLOWED_HOSTS` | Hosts permitidos, sem wildcard |
| `USUARIOS_AUTENTICACAO_EMISSOR` | `iss` esperado, coordenado com Identidade |
| `USUARIOS_AUTENTICACAO_AUDIENCIA` | `aud` esperado, coordenado com Identidade |
| `USUARIOS_AUTENTICACAO_CLIENTE_ID` | `sub` de cliente permitido, coordenado com Identidade |
| `USUARIOS_AUTENTICACAO_ENDERECO_JWKS` | URL JWKS externa; HTTPS fora de desenvolvimento local |

Opcionalmente, `USUARIOS_MYSQL_PORT_HOST` altera a porta local de MySQL, `USUARIOS_PORTA_HOST` altera a porta da API, `USUARIOS_TEMPO_LIMITE_JWKS_SEGUNDOS`, `USUARIOS_RETRY_AFTER_SEGUNDOS` e `USUARIOS_TOLERANCIA_RELOGIO_SEGUNDOS` ajustam limites validados. `USUARIOS_PROXIES_CONFIAVEIS` só deve conter IP/CIDR efetivamente confiáveis.

## Migrations e inicialização

A API não aplica migrations no startup. Inicie MySQL e API; até o schema ser criado, `/health/ready` retorna indisponível, enquanto `/health/live` permanece saudável. Aplique a migration pela ferramenta local, sem apontar para banco compartilhado/externo:

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Usuarios'
dotnet tool restore
$env:ConnectionStrings__Usuarios = 'Server=localhost;Port=13307;Database=usuarios;User=<usuario-local>;Password=<senha-local>'
dotnet tool run dotnet-ef database update --project 'codigo-fonte\Usuarios.Infraestrutura\Usuarios.Infraestrutura.csproj' --startup-project 'codigo-fonte\Usuarios.Infraestrutura\Usuarios.Infraestrutura.csproj' --context ContextoUsuarios
```

Substitua placeholders por valores de teste locais fornecidos externamente; não salve a cadeia com credenciais neste documento. O comando usa a fábrica de design-time da Infraestrutura e exige `ConnectionStrings__Usuarios`.

Validar o Compose antes de iniciar e então conferir prontidão:

```powershell
docker compose config --quiet
docker compose up --build -d
Invoke-WebRequest 'http://localhost:8081/health/live'
Invoke-WebRequest 'http://localhost:8081/health/ready'
```

O endpoint de criação exige JWT de serviço válido; não incluir token verdadeiro em arquivo versionado. Para interromper mantendo o volume local, use `docker compose down`. Remoção de dados do volume é uma operação separada e deliberada.

## Limites operacionais

- Compose não inicia Identidade nem Intermediário.
- Em Production, `AllowedHosts` específico é obrigatório; forwarded headers só são confiáveis para os peers/CIDRs configurados.
- JWKS indisponível não altera probes nem reinicia container/pod. Requisições sem chave confiável recebem falha transitória `503` e `Retry-After`.
- Não introduza secrets reais no build context; `.dockerignore` exclui `.env`, PEM, certificados, arquivos de chave e saídas de build.

## Kubernetes

Usuarios tem namespace e MySQL próprios e atende HTTPS pelo Service `usuarios-api:443`. O JWKS é consultado por HTTPS em `https://identidade-api.identidade.svc.cluster.local/.well-known/jwks.json`; a CA e os SANs são necessários e a validação TLS permanece habilitada.

O runbook em [GUIA_EXECUCAO_COMPLETA.md](../../GUIA_EXECUCAO_COMPLETA.md), seção 11, contém as chaves dos Secrets, criação do MySQL vazio no cluster e execução do Job `migration-job.yaml` usando a imagem `cadastro-seguro/usuarios-migracoes:local`. O bootstrap `scripts/kubernetes/Initialize-KindSecrets.ps1` gera credenciais, certificados e parâmetros de autenticação exclusivos do cluster, sem reutilizar materiais da execução local. A API recebe somente o certificado TLS e os parâmetros públicos/segredos de cliente necessários. O Job consome a connection string do Secret e aplica as migrations versionadas sem depender de banco, dump ou volume local. A API não executa migrations no startup; JWKS não altera liveness/readiness.

Renderize sem aplicar:

```powershell
kubectl kustomize 'C:\Dev\AplicacaoCadastro\Usuarios\manifestos\kubernetes'
```

Nenhum objeto foi aplicado nesta preparação.
