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

Os manifestos em `manifestos/kubernetes/` implantam somente a API, com duas réplicas, Service `ClusterIP`, rolling update, probes, recursos e contexto de segurança não privilegiado. O MySQL é externo ao deployment da API e deve ser provisionado pelo ambiente proprietário do banco.

Provisionar, fora do repositório e usando o gerenciador de segredos do cluster:

- Secret `identidade-conexao-mysql`, chave `cadeia-conexao`.
- Secret `identidade-segredos`, chaves `chave-impressao-digital`, `senha-certificado-protecao`, `usuarios-emissor`, `usuarios-audiencia`, `usuarios-cliente-id`, `usuarios-chave-privada-kid` e `token-acesso-chave-privada-kid`.
- Secret `identidade-material-criptografico`, chaves de arquivo `certificado-protecao.pfx`, `chave-servico-usuarios.pem` e `chave-token-acesso.pem`.

Os três materiais binários são montados somente leitura em `/run/segredos`. Nunca criar ou versionar objetos Secret preenchidos com valores. Provisionar também o `Usuarios__EnderecoBase` no ConfigMap do ambiente; está vazio deliberadamente neste exemplo pois não há API de Usuários no workspace. Valores públicos anteriores de `kid` e respectivos caminhos PEM podem ser acrescentados à configuração de rotação.

O ConfigMap de exemplo restringe `AllowedHosts` aos nomes DNS do Service. Ajuste a lista para o DNS real de cada ambiente, sem wildcard em produção. Se houver Ingress/gateway, cadastre os endereços ou CIDRs confiáveis em `Proxies__EnderecosConfiaveis` e valide que ele envia os headers encaminhados simétricos. A limitação de requisições também usa o MySQL compartilhado, portanto indisponibilidade do banco impede que requisições limitadas avancem.

Exemplo de validação de sintaxe e aplicação em um namespace dedicado já provisionado:

```powershell
kubectl apply --dry-run=client -f manifestos/kubernetes/
kubectl apply -n identidade -f manifestos/kubernetes/
kubectl rollout status -n identidade deployment/identidade-api
kubectl get -n identidade deployment,pods,service
```

`/health/live` verifica somente o processo; `/health/ready` usa o Repository para confirmar conectividade MySQL e ausência de migrations pendentes, sem aplicar migrations, com timeout configurado. A resposta não expõe detalhes internos. Antes de declarar pods prontos, provisionar MySQL e aplicar migrations. O provider oficial Oracle permanece configurado e nenhum banco de outro serviço é implantado por estes manifestos. O `BackgroundService` opera em múltiplas réplicas por meio dos leases persistidos no MySQL.

## Validação e limitações

- A imagem usa build multi-stage .NET 10, usuário não privilegiado, runtime ASP.NET e verificação de saúde HTTP.
- A conexão à API de Usuários é configurada externamente; sua ausência no workspace impede validar o fluxo entre microsserviços.
- O key ring de Data Protection em produção é compartilhado por EF Core/MySQL e protegido pelo certificado externo.
- A API não aplica migrations automaticamente. O provisionamento do schema deve ocorrer antes de declarar readiness operacional completa.
