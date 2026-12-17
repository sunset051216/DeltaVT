param(
 [Parameter(Mandatory=$true)][string]$LegacyExe,
 [Parameter(Mandatory=$true)][string]$LegacyManifest,
 [Parameter(Mandatory=$true)][string]$Certificate,
 [Parameter(Mandatory=$true)][string]$Manifest,
 [Parameter(Mandatory=$true)][string]$Asset
)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new()
$legacy=(Resolve-Path -LiteralPath $LegacyExe).Path
$old=[IO.File]::ReadAllText((Resolve-Path -LiteralPath $LegacyManifest).Path).Trim()
$m=[regex]::Match($old,'\A(v2\.1\.1) ([a-f0-9]{64}) ([A-Za-z0-9+/=]+)\z')
if(!$m.Success){throw 'Public Latest was not the expected 2.1.1 manifest at verification time'}
$cert=[Security.Cryptography.X509Certificates.X509Certificate2]::new((Resolve-Path -LiteralPath $Certificate).Path)
$key=[Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPublicKey($cert)
try{
 $header=$m.Groups[1].Value+' '+$m.Groups[2].Value
 if(!$key.VerifyData([Text.Encoding]::ASCII.GetBytes($header),[Convert]::FromBase64String($m.Groups[3].Value),
  [Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)){throw 'Public 2.1.1 manifest signature mismatch'}
}finally{$key.Dispose()}
if((Get-FileHash -LiteralPath $legacy -Algorithm SHA256).Hash.ToLowerInvariant() -ne $m.Groups[2].Value){throw 'Public 2.1.1 executable hash mismatch'}
if((Get-AuthenticodeSignature -LiteralPath $legacy).SignerCertificate.Thumbprint -ne $cert.Thumbprint){throw 'Unexpected signer for public 2.1.1 executable'}

# Load the signed historical binary only after cryptographic verification. Never invoke Main or install into a real path.
$a=[Reflection.Assembly]::LoadFrom($legacy)
$mode=$a.GetType('Mode',$true)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$validate=$mode.GetMethod('Validate',$flags)
$payload=$mode.GetMethod('VerifyPayload',$flags)
$line=[IO.File]::ReadAllText((Resolve-Path -LiteralPath $Manifest).Path)
$argsForRead=[object[]]@($line,'')
$version=$validate.Invoke($null,$argsForRead)
if($version.ToString() -ne '2.2.0'){throw '2.1.1 did not decode the expected new version'}
$bytes=[IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Asset).Path)
$null=$payload.Invoke($null,[object[]]@($bytes,[string]$argsForRead[1]))
Write-Output "PASS: the old 2.1.1 updater accepted the genuine 2.2.0 manifest and executable."
function Test-InvalidData($ErrorRecord) {
 for($ex=$ErrorRecord.Exception;$null -ne $ex;$ex=$ex.InnerException){
  if($ex -is [IO.InvalidDataException]){return $true}
 }
 return $false
}
$rejectSignature=$false
try{$null=$validate.Invoke($null,[object[]]@($line.Replace('v2.2.0','v2.2.1'),''))}
catch {if(Test-InvalidData $_){$rejectSignature=$true}else{throw}}
if(!$rejectSignature){throw '2.1.1 unexpectedly accepted a modified manifest'}
$bytes[$bytes.Length-1]=$bytes[$bytes.Length-1] -bxor 1
$rejectPayload=$false
try{$null=$payload.Invoke($null,[object[]]@($bytes,[string]$argsForRead[1]))
Write-Output "PASS: the old 2.1.1 updater accepted the genuine 2.2.0 manifest and executable."}
catch {if(Test-InvalidData $_){$rejectPayload=$true}else{throw}}
if(!$rejectPayload){throw '2.1.1 unexpectedly accepted a modified executable'}
Write-Output 'PASS: public v2.1.1 HTTPS assets signature/hash checked; its actual updater accepts exact v2.2.0 manifest + EXE, rejects altered manifest + EXE.'
