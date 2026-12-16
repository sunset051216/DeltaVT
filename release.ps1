$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
.\build.ps1
$public=[Security.Cryptography.X509Certificates.X509Certificate2]::new("$PWD\DeltaVT.cer")
$cert=Get-Item "Cert:\CurrentUser\My\$($public.Thumbprint)"
$sign=(Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" | Sort-Object FullName | Select-Object -Last 1).FullName
$exe="$PWD\out\DeltaVT.exe"
& $sign sign /fd SHA256 /sha1 $cert.Thumbprint $exe
if($LASTEXITCODE){throw 'Authenticode signing failed'}
if((Get-AuthenticodeSignature $exe).SignerCertificate.Thumbprint -ne $cert.Thumbprint){throw 'Wrong signer'}
$hash=(Get-FileHash $exe).Hash.ToLowerInvariant()
$version=[Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString(3)
$data="v$version $hash"
$key=[Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($cert)
try{
 $sig=$key.SignData([Text.Encoding]::ASCII.GetBytes($data),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
}finally{$key.Dispose()}
"$data $([Convert]::ToBase64String($sig))" | Set-Content out\update.txt -Encoding ascii
Compress-Archive -Path $exe,README.md,DeltaForce.md,Lucide-LICENSE.txt,test.png,delta.png,games.png,out\update.txt -DestinationPath out\DeltaVT-win-x64.zip -Force
'DeltaVT-win-x64.zip','DeltaVT.exe','update.txt' | ForEach-Object {
 $file=$_
 "$((Get-FileHash "out\$file").Hash.ToLowerInvariant())  $file"
} | Set-Content out\SHA256SUMS.txt -Encoding ascii
