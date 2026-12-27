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

Os manifestos criam somente um Deployment de duas réplicas, ConfigMap e Service `ClusterIP`. O destino padrão do ConfigMap aponta para o Service HTTP interno `identidade-api:80`, encontrado nos manifestos atuais de Identidade no namespace `default`; ajuste o endereço, o namespace e `AllowedHosts` ao ambiente antes de instalar. O Service do Gateway não é publicado na Internet e não há Ingress neste conjunto de manifestos.

O salto interno Gateway→Identidade usa HTTP porque o Service existente de Identidade publica HTTP; este repositório não adiciona TLS a esse serviço. Para exposição externa, um Ingress/edge com TLS e configuração de proxies confiáveis precisa ser provisionado e validado separadamente. Os manifestos não contêm certificados nem Secrets.

Renderizar e validar localmente sem consultar/aplicar recursos ao cluster:

```powershell
kubectl kustomize 'C:\Dev\AplicacaoCadastro\Gateway\manifestos\kubernetes'
```

`kubectl apply --dry-run=client` foi tentado, mas a ferramenta consultou discovery do contexto ativo `istio-lab` e falhou porque a API não forneceu o grupo esperado. Nenhum objeto foi aplicado. A validação schema server-side requer cluster isolado e autorizado; não foi executada. Não aplicar manifestos reais nem publicar recursos nesta implementação.
