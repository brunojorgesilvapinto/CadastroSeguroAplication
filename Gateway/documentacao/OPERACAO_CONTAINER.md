# Operação em container — Gateway

## Execução local

O Compose desta aplicação inicia somente o Gateway. Não inicia Identidade, Usuários nem bancos. Por padrão, o destino é o perfil HTTP local da Identidade (`http://localhost:5121/`) acessado pelo contêiner como `host.docker.internal`; pode ser substituído por `GATEWAY_IDENTIDADE_ENDERECO`. Não use credenciais na URL.

```powershell
Set-Location 'C:\Dev\AplicacaoCadastro\Gateway'
docker compose config --quiet
docker compose build
docker compose up -d
curl.exe --fail http://localhost:8080/health/live
curl.exe --fail http://localhost:8080/health/ready
```

Configure `GATEWAY_PORTA_HOST` para mudar a porta local e `GATEWAY_ALLOWED_HOSTS` para os hosts usados no teste. Os endpoints de saúde não fazem chamadas à Identidade. Se a Identidade não estiver executando, as rotas encaminhadas falharão no serviço de destino e as verificações de saúde continuarão saudáveis.

Para parar apenas o projeto Compose deste diretório:

```powershell
docker compose down
```

## Configuração por ambiente

- `ReverseProxy:Routes` e `ReverseProxy:Clusters` definem a topologia YARP.
- Endereço do cluster da Identidade é fornecido por `ReverseProxy__Clusters__identidade__Destinations__identidade__Address`.
- `AllowedHosts` precisa enumerar hosts específicos fora de `Development` e `Testing`.
- `Proxies__EnderecosConfiaveis` recebe IPs ou redes CIDR confiáveis, um valor por índice de configuração. Sem proxies definidos, cabeçalhos encaminhados recebidos não são processados. YARP substitui os `X-Forwarded-*` recebidos por valores calculados a partir da conexão aceita.
- Nenhum segredo é necessário ou versionado pelo Gateway.

## Kubernetes

O Gateway tem namespace `gateway`, Service HTTPS `gateway-api:443` e chama Identidade por HTTPS usando o FQDN `identidade-api.identidade.svc.cluster.local`. Certificados, CA, imagem local `cadastro-seguro/gateway:local`, configuração e probes são descritos no runbook Kubernetes em [GUIA_EXECUCAO_COMPLETA.md](../../GUIA_EXECUCAO_COMPLETA.md), seção 11. O Service é `ClusterIP`; Istio/Ingress não é requisito nem está incluído.

Renderize sem aplicar recursos:

```powershell
kubectl kustomize 'C:\Dev\AplicacaoCadastro\Gateway\manifestos\kubernetes'
```

Nenhum recurso foi aplicado nesta preparação.
