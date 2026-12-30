[CmdletBinding()]
param([string]$ClusterName = 'cadastro-lab')

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$secretDirectory = Join-Path $env:LOCALAPPDATA 'AplicacaoCadastro\kubernetes-segredos'

function Invoke-OpenSsl {
    param([Parameter(Mandatory=$true)][string[]]$Arguments)

    # PowerShell 5.1 pode tratar o stderr de executaveis nativos como erro
    # terminante quando ErrorActionPreference = Stop, mesmo com exit code 0.
    $erroAnterior = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'

    try {
        $output = & openssl @Arguments 2>&1
        $codigoSaida = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $erroAnterior
    }

    if ($codigoSaida -ne 0) {
        throw "OpenSSL falhou (codigo de saida: $codigoSaida)."
    }
}

function Write-SecretFile {
    param([string]$Name, [string]$Value)
    $path = Join-Path $secretDirectory $Name
    [System.IO.File]::WriteAllText($path, $Value, [System.Text.Encoding]::ASCII)
    return $path
}

function New-RandomHex {
    param([int]$Bytes = 32)
    $value = & openssl rand -hex $Bytes
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($value)) { throw 'Falha ao gerar valor aleatório com OpenSSL.' }
    return $value.Trim()
}

function New-ServerPfx {
    param([string]$Name, [string]$DnsName)
    $key = Join-Path $secretDirectory "$Name.key"
    $csr = Join-Path $secretDirectory "$Name.csr"
    $cert = Join-Path $secretDirectory "$Name.crt"
    $ext = Join-Path $secretDirectory "$Name.ext"
    $pfx = Join-Path $secretDirectory "$Name.pfx"
    $passwordFile = Write-SecretFile "$Name-senha.txt" (New-RandomHex)
@"
basicConstraints=CA:FALSE
keyUsage=digitalSignature,keyEncipherment
extendedKeyUsage=serverAuth
subjectAltName=DNS:$DnsName
"@ | Set-Content -LiteralPath $ext -Encoding ASCII
    Invoke-OpenSsl @('req','-new','-newkey','rsa:2048','-nodes','-keyout',$key,'-out',$csr,'-subj',"/CN=$DnsName")
    Invoke-OpenSsl @('x509','-req','-in',$csr,'-CA',(Join-Path $secretDirectory 'lab-ca.crt'),'-CAkey',(Join-Path $secretDirectory 'lab-ca.key'),'-CAcreateserial','-out',$cert,'-days','365','-sha256','-extfile',$ext)
    Invoke-OpenSsl @('pkcs12','-export','-out',$pfx,'-inkey',$key,'-in',$cert,'-certfile',(Join-Path $secretDirectory 'lab-ca.crt'),'-passout',"file:$passwordFile")
    Remove-Item -LiteralPath $key,$csr,$cert,$ext -Force
    return @{ Pfx = $pfx; Password = $passwordFile }
}

function Set-SecretFromFiles {
    param([string]$Name, [string]$Namespace, [string[]]$Mappings)
    $yaml = & kubectl create secret generic $Name -n $Namespace @Mappings --dry-run=client -o yaml
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace(($yaml -join ''))) { throw "Falha ao preparar Secret $Name em $Namespace." }
    $yaml | & kubectl apply -f -
    if ($LASTEXITCODE -ne 0) { throw "Falha ao aplicar Secret $Name em $Namespace." }
}

foreach ($tool in @('openssl','kind','kubectl')) {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool não encontrado no PATH." }
}
$clusters = @(kind get clusters)
if ($LASTEXITCODE -ne 0 -or $clusters -notcontains $ClusterName) { throw "O cluster kind '$ClusterName' não existe." }
kubectl config use-context "kind-$ClusterName" | Out-Null
if ($LASTEXITCODE -ne 0 -or (kubectl config current-context) -ne "kind-$ClusterName") { throw 'Contexto Kubernetes incorreto.' }

if (Test-Path -LiteralPath $secretDirectory) {
    if (@(Get-ChildItem -LiteralPath $secretDirectory -Force).Count -gt 0) { throw "A pasta $secretDirectory já contém arquivos. Nada será sobrescrito." }
} else {
    New-Item -ItemType Directory -Path $secretDirectory -Force | Out-Null
}
$account = "$env:USERDOMAIN\$env:USERNAME"
& icacls.exe $secretDirectory /inheritance:r /grant:r ($account + ':(OI)(CI)F') | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Não foi possível restringir as permissões da pasta de segredos.' }

$namespaces = @(
    @{ Name='gateway'; Manifest='Gateway\manifestos\kubernetes\namespace.yaml' },
    @{ Name='identidade'; Manifest='Identidade\manifestos\kubernetes\namespace.yaml' },
    @{ Name='usuarios'; Manifest='Usuarios\manifestos\kubernetes\namespace.yaml' }
)
foreach ($item in $namespaces) {
    & kubectl apply -f (Join-Path $root $item.Manifest) | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Falha ao preparar namespace $($item.Name)." }
}

$expectedSecrets = @(
    @{ Namespace='gateway'; Name='laboratorio-ca' }, @{ Namespace='gateway'; Name='gateway-api-tls' }, @{ Namespace='gateway'; Name='gateway-api-secrets' },
    @{ Namespace='identidade'; Name='laboratorio-ca' }, @{ Namespace='identidade'; Name='identidade-api-tls' }, @{ Namespace='identidade'; Name='identidade-mysql' },
    @{ Namespace='identidade'; Name='identidade-conexao-mysql' }, @{ Namespace='identidade'; Name='identidade-segredos' }, @{ Namespace='identidade'; Name='identidade-material-criptografico' },
    @{ Namespace='usuarios'; Name='laboratorio-ca' }, @{ Namespace='usuarios'; Name='usuarios-mysql' }, @{ Namespace='usuarios'; Name='usuarios-api-tls' }, @{ Namespace='usuarios'; Name='usuarios-api-secrets' }
)
foreach ($secret in $expectedSecrets) {
    $found = & kubectl get secret $secret.Name -n $secret.Namespace --ignore-not-found -o name
    if ($LASTEXITCODE -ne 0) { throw "Falha ao consultar Secrets em $($secret.Namespace)." }
    if (-not [string]::IsNullOrWhiteSpace(($found -join ''))) { throw "Secret $($secret.Name) já existe em $($secret.Namespace). Nada será regenerado." }
}

# A chave privada da CA permanece na pasta local protegida; somente o certificado público é distribuído.
Invoke-OpenSsl @('req','-x509','-newkey','rsa:4096','-sha256','-days','3650','-nodes','-keyout',(Join-Path $secretDirectory 'lab-ca.key'),'-out',(Join-Path $secretDirectory 'lab-ca.crt'),'-subj','/CN=AplicacaoCadastro laboratorio CA')
$gatewayTls = New-ServerPfx 'gateway-api' 'gateway-api.gateway.svc.cluster.local'
$identidadeTls = New-ServerPfx 'identidade-api' 'identidade-api.identidade.svc.cluster.local'
$usuariosTls = New-ServerPfx 'usuarios-api' 'usuarios-api.usuarios.svc.cluster.local'

# Certificado persistente de Data Protection e pares RSA exclusivos deste ambiente.
$dpKey = Join-Path $secretDirectory 'protecao.key'
$dpCert = Join-Path $secretDirectory 'protecao.crt'
$dpPfx = Join-Path $secretDirectory 'protecao.pfx'
$dpPassword = Write-SecretFile 'certificado-protecao-senha.txt' (New-RandomHex)
Invoke-OpenSsl @('req','-x509','-newkey','rsa:2048','-sha256','-days','3650','-nodes','-keyout',$dpKey,'-out',$dpCert,'-subj','/CN=Identidade-DataProtection')
Invoke-OpenSsl @('pkcs12','-export','-out',$dpPfx,'-inkey',$dpKey,'-in',$dpCert,'-passout',"file:$dpPassword")
Remove-Item -LiteralPath $dpKey,$dpCert -Force
$servicePrivateKey = Join-Path $secretDirectory 'servico-usuarios-privada.pem'
$accessPrivateKey = Join-Path $secretDirectory 'token-acesso-privada.pem'
Invoke-OpenSsl @('genpkey','-algorithm','RSA','-pkeyopt','rsa_keygen_bits:2048','-out',$servicePrivateKey)
Invoke-OpenSsl @('genpkey','-algorithm','RSA','-pkeyopt','rsa_keygen_bits:2048','-out',$accessPrivateKey)

$idDbUser='cadastro_identidade'; $idDbPassword=New-RandomHex; $idRootPassword=New-RandomHex
$usersDbUser='cadastro_usuarios'; $usersDbPassword=New-RandomHex; $usersRootPassword=New-RandomHex
$idConnection="Server=mysql.identidade.svc.cluster.local;Port=3306;Database=identidade;User=$idDbUser;Password=$idDbPassword"
$usersConnection="Server=mysql.usuarios.svc.cluster.local;Port=3306;Database=usuarios;User=$usersDbUser;Password=$usersDbPassword"
$instanceId=[guid]::NewGuid().ToString('N')
$serviceIssuer="Identidade-Servico-$instanceId"; $serviceAudience="Usuarios-API-$instanceId"
$serviceClientId="identidade-servico-$instanceId"; $serviceKid="servico-usuarios-$instanceId"; $accessKid="token-acesso-$instanceId"
$hmac = & openssl rand -base64 32
if ($LASTEXITCODE -ne 0) { throw 'Falha ao gerar chave HMAC.' }

$files = @{
    'identidade-mysql-username.txt'=$idDbUser; 'identidade-mysql-password.txt'=$idDbPassword; 'identidade-mysql-root-password.txt'=$idRootPassword
    'identidade-connection-string.txt'=$idConnection
    'usuarios-mysql-username.txt'=$usersDbUser; 'usuarios-mysql-password.txt'=$usersDbPassword; 'usuarios-mysql-root-password.txt'=$usersRootPassword
    'usuarios-connection-string.txt'=$usersConnection
    'identidade-hmac-v1.txt'=$hmac.Trim()
    'usuarios-emissor.txt'=$serviceIssuer; 'usuarios-audiencia.txt'=$serviceAudience; 'usuarios-cliente-id.txt'=$serviceClientId
    'usuarios-chave-kid.txt'=$serviceKid; 'token-acesso-kid.txt'=$accessKid
    'identidade-api-tls-senha.txt'=(Get-Content -Raw $identidadeTls.Password).Trim()
    'gateway-api-tls-senha.txt'=(Get-Content -Raw $gatewayTls.Password).Trim()
    'usuarios-api-tls-senha.txt'=(Get-Content -Raw $usuariosTls.Password).Trim()
    'usuarios-jwks-url.txt'='https://identidade-api.identidade.svc.cluster.local/.well-known/jwks.json'
}
foreach ($entry in $files.GetEnumerator()) { Write-SecretFile $entry.Key $entry.Value | Out-Null }

$ca=Join-Path $secretDirectory 'lab-ca.crt'
Set-SecretFromFiles 'laboratorio-ca' 'gateway' @("--from-file=ca.crt=$ca")
Set-SecretFromFiles 'laboratorio-ca' 'identidade' @("--from-file=ca.crt=$ca")
Set-SecretFromFiles 'laboratorio-ca' 'usuarios' @("--from-file=ca.crt=$ca")
Set-SecretFromFiles 'gateway-api-tls' 'gateway' @("--from-file=certificado.pfx=$($gatewayTls.Pfx)")
Set-SecretFromFiles 'gateway-api-secrets' 'gateway' @("--from-file=CertificadoTlsSenha=$(Join-Path $secretDirectory 'gateway-api-tls-senha.txt')")

Set-SecretFromFiles 'identidade-api-tls' 'identidade' @("--from-file=certificado.pfx=$($identidadeTls.Pfx)")
Set-SecretFromFiles 'identidade-mysql' 'identidade' @("--from-file=username=$(Join-Path $secretDirectory 'identidade-mysql-username.txt')","--from-file=password=$(Join-Path $secretDirectory 'identidade-mysql-password.txt')","--from-file=root-password=$(Join-Path $secretDirectory 'identidade-mysql-root-password.txt')")
Set-SecretFromFiles 'identidade-conexao-mysql' 'identidade' @("--from-file=cadeia-conexao=$(Join-Path $secretDirectory 'identidade-connection-string.txt')")
Set-SecretFromFiles 'identidade-segredos' 'identidade' @(
    "--from-file=chave-impressao-digital=$(Join-Path $secretDirectory 'identidade-hmac-v1.txt')",
    "--from-file=senha-certificado-protecao=$dpPassword",
    "--from-file=usuarios-emissor=$(Join-Path $secretDirectory 'usuarios-emissor.txt')",
    "--from-file=usuarios-audiencia=$(Join-Path $secretDirectory 'usuarios-audiencia.txt')",
    "--from-file=usuarios-cliente-id=$(Join-Path $secretDirectory 'usuarios-cliente-id.txt')",
    "--from-file=usuarios-chave-privada-kid=$(Join-Path $secretDirectory 'usuarios-chave-kid.txt')",
    "--from-file=token-acesso-chave-privada-kid=$(Join-Path $secretDirectory 'token-acesso-kid.txt')",
    "--from-file=identidade-api-tls-senha=$(Join-Path $secretDirectory 'identidade-api-tls-senha.txt')")
Set-SecretFromFiles 'identidade-material-criptografico' 'identidade' @("--from-file=certificado-protecao.pfx=$dpPfx","--from-file=chave-servico-usuarios.pem=$servicePrivateKey","--from-file=chave-token-acesso.pem=$accessPrivateKey")

Set-SecretFromFiles 'usuarios-mysql' 'usuarios' @("--from-file=username=$(Join-Path $secretDirectory 'usuarios-mysql-username.txt')","--from-file=password=$(Join-Path $secretDirectory 'usuarios-mysql-password.txt')","--from-file=root-password=$(Join-Path $secretDirectory 'usuarios-mysql-root-password.txt')")
Set-SecretFromFiles 'usuarios-api-tls' 'usuarios' @("--from-file=certificado.pfx=$($usuariosTls.Pfx)")
Set-SecretFromFiles 'usuarios-api-secrets' 'usuarios' @(
    "--from-file=ConnectionStrings__Usuarios=$(Join-Path $secretDirectory 'usuarios-connection-string.txt')",
    "--from-file=AutenticacaoServico__Emissor=$(Join-Path $secretDirectory 'usuarios-emissor.txt')",
    "--from-file=AutenticacaoServico__Audiencia=$(Join-Path $secretDirectory 'usuarios-audiencia.txt')",
    "--from-file=AutenticacaoServico__ClienteId=$(Join-Path $secretDirectory 'usuarios-cliente-id.txt')",
    "--from-file=AutenticacaoServico__EnderecoJwks=$(Join-Path $secretDirectory 'usuarios-jwks-url.txt')",
    "--from-file=CertificadoTlsSenha=$(Join-Path $secretDirectory 'usuarios-api-tls-senha.txt')")

Write-Host ''
Write-Host 'Bootstrap de Secrets concluído. Nenhum valor secreto foi exibido.'
Write-Host "Arquivos protegidos: $secretDirectory"
Write-Host 'A chave privada da CA permanece fora do cluster. Preserve esta pasta enquanto o ambiente estiver em uso.'
