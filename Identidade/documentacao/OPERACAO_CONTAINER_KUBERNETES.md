# Operação em container e Kubernetes

## Docker Compose local

O `docker-compose.yml` cria uma instância MySQL 8.4 com volume persistente próprio e a API de Identidade. A porta MySQL é publicada somente em loopback (`127.0.0.1:13306`, configurável por `MYSQL_PORT_HOST`) para permitir migrações locais. O perfil Compose é para desenvolvimento/testes locais; não combina bases de dados dos serviços.

### Execução direta da API no Windows

A API não precisa de MySQL nem aplica migrations para iniciar. Para proteção criptográfica local, mantenha os arquivos fora do repositório e use um PFX durável; não regenere o certificado sem preservar a possibilidade de ler o key ring anterior.

Exemplo com OpenSSL instalado:

```powershell
$diretorioSegredos = Join-Path $env:LOCALAPPDATA 'AplicacaoCadastro\Identidade\segredos'
New-Item -ItemType Directory -Force $diretorioSegredos | Out-Null
$env:ProtecaoDados__Certificado__Caminho = Join-Path $diretorioSegredos 'protecao.pfx'
$env:ProtecaoDados__Certificado__Senha = (openssl rand -hex 32)
$chavePrivada = Join-Path $diretorioSegredos 'protecao.key'
$certificado = Join-Path $diretorioSegredos 'protecao.crt'
openssl req -x509 -newkey rsa:2048 -keyout $chavePrivada -out $certificado -days 365 -nodes -subj '/CN=Identidade local'
openssl pkcs12 -export -out $env:ProtecaoDados__Certificado__Caminho -inkey $chavePrivada -in $certificado -passout "pass:$env:ProtecaoDados__Certificado__Senha"
$env:Seguranca__ImpressaoDigital__ChaveBase64 = (openssl rand -base64 32)
dotnet run --project 'C:\Dev\AplicacaoCadastro\Identidade\codigo-fonte\Identidade.API\Identidade.API.csproj' --launch-profile http
```

A API estará em `http://localhost:5121`; OpenAPI em desenvolvimento: `/openapi/v1.json`. A pasta local do key ring Data Protection é mantida separadamente em `%LOCALAPPDATA%\AplicacaoCadastro\Identidade\ChavesProtecao`. Para usar login/JWT e a integração HTTP, provisionar também as configurações e PEMs externos descritos em `ARQUITETURA.md`; a integração remota não funciona até a API de Usuários estar disponível.

Antes de subir o ambiente, forneça por variáveis de ambiente ou por um arquivo `.env` local não versionado:

- `MYSQL_USER`, `MYSQL_PASSWORD`, `MYSQL_ROOT_PASSWORD`.
- Opcional: `MYSQL_PORT_HOST` para alterar a porta local 13306.
- `IDENTIDADE_IMPRESSAO_DIGITAL_CHAVE`: chave Base64 aleatória de pelo menos 32 bytes.
- `IDENTIDADE_ALLOWED_HOSTS` (opcional): lista de hosts separados por `;` para o filtro HTTP do Compose; em produção, informe somente nomes/IPs efetivamente usados.
- `IDENTIDADE_CERTIFICADO_PROTECAO_ARQUIVO`, `IDENTIDADE_CERTIFICADO_PROTECAO_SENHA`.
- `IDENTIDADE_CHAVE_TOKEN_ACESSO_ARQUIVO`, `IDENTIDADE_TOKEN_ACESSO_KID`.
- `USUARIOS_ENDERECO_BASE`, `USUARIOS_EMISSOR`, `USUARIOS_AUDIENCIA`, `USUARIOS_CLIENTE_ID`.
- `IDENTIDADE_CHAVE_SERVICO_USUARIOS_ARQUIVO`, `USUARIOS_CHAVE_SERVICO_KID`.

Arquivos PFX/PEM permanecem externos, são montados como Docker secrets e não entram no contexto de build (`.dockerignore`). O Compose falha explicitamente se alguma configuração ou arquivo exigido estiver ausente. A API não executa migrations durante o startup; aplique-as por procedimento operacional separado.

As quotas de cadastro, login, consulta e refresh/revogação são globais entre réplicas e dependem da tabela MySQL `ContadoresLimiteRequisicoes`. Se o banco não puder validar uma quota, as rotas limitadas respondem `503`. Atrás de proxy, configure `Proxies__EnderecosConfiaveis` com os IPs/CIDRs dos proxies; não confie em `X-Forwarded-For` de peers não cadastrados.

### Rotação da chave HMAC de idempotência

A configuração legada `Seguranca__ImpressaoDigital__ChaveBase64` representa a chave `v1`. Para ativar uma nova chave, forneça `Seguranca__ImpressaoDigital__VersaoChaveAtiva` e `Seguranca__ImpressaoDigital__ChavesBase64__v2` externamente, mantendo também a chave antiga configurada como `v1` (pela propriedade legada ou pelo dicionário). No Kubernetes, o ConfigMap de exemplo inicia com versão `v1`; um Secret opcional `identidade-chaves-hmac` pode fornecer variáveis de ambiente do formato `Seguranca__ImpressaoDigital__ChavesBase64__{versão}`. Implante de forma coordenada: todas as réplicas devem ter ambas as chaves antes de alterar a versão ativa. Antes de remover uma chave antiga, execute no procedimento controlado de manutenção e com credenciais de leitura:

```sql
SELECT DISTINCT r.VersaoChaveImpressao
FROM RegistrosIdempotenciaCadastro AS r
INNER JOIN Identidades AS i ON i.Identificador = r.IdentificadorIdentidade
WHERE r.ExpiraEmUtc > UTC_TIMESTAMP(6) OR i.Situacao = 'Pendente';
```

Não remova uma versão retornada pela consulta. As repetições de cadastro buscam a versão gravada e precisam da chave correspondente para validar o payload.

Comandos, a partir de `Identidade/`:

```powershell
docker compose config
docker compose build
docker compose up -d
Invoke-WebRequest http://localhost:8080/health/live
Invoke-WebRequest http://localhost:8080/health/ready
```

Para parar os containers preservando o volume persistente do MySQL: `docker compose down`. Para remover deliberadamente os dados locais, remover o volume `dados-mysql-identidade` em uma operação separada.

Aplicar o schema inicial explicitamente após o MySQL ficar saudável, sem fazer migrations automáticas durante o startup da API:

```powershell
$env:ConnectionStrings__Identidade = "Server=localhost;Port=13306;Database=identidade;User=$env:MYSQL_USER;Password=$env:MYSQL_PASSWORD"
dotnet ef database update --project codigo-fonte/Identidade.Infraestrutura/Identidade.Infraestrutura.csproj --startup-project codigo-fonte/Identidade.Infraestrutura/Identidade.Infraestrutura.csproj
```

## Kubernetes

Os manifestos atuais mantêm Identidade em namespace próprio, MySQL independente (StatefulSet/PVC) e Service HTTPS `identidade-api:443`. A integração direta usa `https://usuarios-api.usuarios.svc.cluster.local/`; JWKS também é servido somente por HTTPS, e Usuarios confia na CA montada no Pod. Migrations não são executadas no startup da API; são aplicadas pelo Job Kubernetes antes do Deployment.

O runbook principal está em [GUIA_EXECUCAO_COMPLETA.md](../../GUIA_EXECUCAO_COMPLETA.md), seção 11. Ele documenta SAN/CA, Secrets, criação de MySQL vazio no cluster e execução do Job `migration-job.yaml` usando a imagem `cadastro-seguro/identidade-migracoes:local`. O bootstrap `scripts/kubernetes/Initialize-KindSecrets.ps1` gera credenciais, HMAC, chaves RS256, PFX de Data Protection, CA e TLS exclusivos do cluster. Não reutiliza os materiais da execução local. A chave privada da CA e os materiais privados permanecem em pasta externa protegida; somente os Secrets necessários são distribuídos aos namespaces. O Job consome a connection string do Secret e aplica as migrations versionadas sem depender de banco, dump ou volume local.

Renderize sem aplicar:

```powershell
kubectl kustomize 'C:\Dev\AplicacaoCadastro\Identidade\manifestos\kubernetes'
```

`/health/live` verifica o processo; `/health/ready` valida MySQL/schema. Nenhum recurso foi aplicado nesta preparação.
