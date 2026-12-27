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

Os arquivos em `manifestos/kubernetes/` implantam somente a API e seu Service interno `ClusterIP`; não provisionam MySQL. O Deployment base usa duas réplicas, a imagem local `usuarios-api:etapa-09`, execução sem privilégios, filesystem somente leitura e limites iniciais de CPU/memória. Antes do deploy real, substitua a imagem por artefato versionado no registry do ambiente e ajuste recursos/hostnames para o cluster.

Provisionar externamente o Secret `usuarios-api-secrets` com as chaves `ConnectionStrings__Usuarios`, `AutenticacaoServico__Emissor`, `AutenticacaoServico__Audiencia`, `AutenticacaoServico__ClienteId`, `AutenticacaoServico__EnderecoJwks` e `CertificadoTlsSenha`; e o Secret `usuarios-api-tls` com o arquivo PFX na chave `certificado.pfx`. O manifesto não contém Secret preenchido. O certificado precisa ter SAN para o DNS do Service e a cadeia precisa ser confiável pelo serviço chamador. O ConfigMap versionado contém hostnames internos, porta HTTP/HTTPS e caminhos públicos; ajuste `AllowedHosts`, SAN e cabeçalhos `Host` das probes juntos quando namespace/nome DNS mudar. O Service publica HTTPS na porta 443 para Kestrel na 8443.

Antes de provisionar o Secret, alinhe `iss`, `aud`, `sub` permitido e endereço JWKS com a configuração da Identidade. O valor de `ConnectionStrings__Usuarios` aponta exclusivamente ao banco lógico próprio de Usuários; não reutilize a cadeia da Identidade.

Aplicar migrations por etapa controlada de CI/operação antes de tornar a nova versão pronta, usando a ferramenta local `dotnet-ef` e a cadeia fornecida pelo gerenciador externo. A API e as réplicas não executam migrations no startup. Readiness verifica conexão, histórico de migrations e estrutura essencial através do Repository; indisponibilidade de JWKS não afeta liveness, readiness nem reinicia pods.

Validar a sintaxe/schema contra contexto autorizado em modo dry-run antes de qualquer aplicação real:

```powershell
kubectl apply --dry-run=server --validate=true -f manifestos/kubernetes/
```

O Service é interno; ingress/roteamento externo fica a cargo da configuração de rede aprovada. A aplicação real requer provisionar o Secret e a imagem no cluster; não executar `kubectl apply` de produção sem esses pré-requisitos e autorização operacional.
